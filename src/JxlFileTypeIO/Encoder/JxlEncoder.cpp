////////////////////////////////////////////////////////////////////////
//
// This file is part of pdn-jpegxl, a FileType plugin for Paint.NET
// that loads and saves JPEG XL images.
//
// Copyright (c) 2022, 2023, 2024, 2025, 2026 Nicholas Hayes
//
// This file is licensed under the MIT License.
// See LICENSE.txt for complete licensing and attribution information.
//
////////////////////////////////////////////////////////////////////////

#include "JxlEncoder.h"
#include "ChunkedFrameInputSource.h"
#include "OutputProcessor.h"
#include <jxl/encode_cxx.h>
#include <array>
#include <stdexcept>
#include <vector>
#include <jxl/resizable_parallel_runner.h>
#include <jxl/resizable_parallel_runner_cxx.h>

namespace
{

    // Builds an enumerated JxlColorEncoding from CICP code points (ITU-T H.273). Returns false if the primaries
    // or transfer characteristics have no JPEG XL equivalent; the caller treats that as an error, because the
    // managed IsNativeExpressible only sends expressible code points and no ICC fallback accompanies CICP.
    // JPEG XL decodes to full-range RGB, so the CICP matrix coefficients and video full range flag are implied
    // and not consulted here.
    // The IsNativeExpressible method in JpegXLSave is kept synchronized with this method.
    bool BuildColorEncodingFromCicp(const EncoderImageMetadata* metadata, JxlColorEncoding& colorEncoding)
    {
        colorEncoding.color_space = JXL_COLOR_SPACE_RGB;
        colorEncoding.rendering_intent = JXL_RENDERING_INTENT_RELATIVE;

        switch (static_cast<CicpColorPrimaries>(metadata->cicpColorPrimaries))
        {
        case CicpColorPrimaries::Bt709:
            colorEncoding.primaries = JXL_PRIMARIES_SRGB;
            colorEncoding.white_point = JXL_WHITE_POINT_D65;
            break;
        case CicpColorPrimaries::Bt2020:
            colorEncoding.primaries = JXL_PRIMARIES_2100;
            colorEncoding.white_point = JXL_WHITE_POINT_D65;
            break;
        case CicpColorPrimaries::Smpte431:
            colorEncoding.primaries = JXL_PRIMARIES_P3;
            colorEncoding.white_point = JXL_WHITE_POINT_DCI;
            break;
        case CicpColorPrimaries::Smpte432:
            colorEncoding.primaries = JXL_PRIMARIES_P3;
            colorEncoding.white_point = JXL_WHITE_POINT_D65;
            break;
        default:
            return false;
        }

        switch (static_cast<CicpTransferCharacteristics>(metadata->cicpTransferCharacteristics))
        {
        case CicpTransferCharacteristics::Bt709:
        case CicpTransferCharacteristics::Bt601:
        case CicpTransferCharacteristics::Bt2020TenBit:
        case CicpTransferCharacteristics::Bt2020TwelveBit:
            colorEncoding.transfer_function = JXL_TRANSFER_FUNCTION_709;
            break;
        case CicpTransferCharacteristics::Linear:
            colorEncoding.transfer_function = JXL_TRANSFER_FUNCTION_LINEAR;
            break;
        case CicpTransferCharacteristics::Srgb:
            colorEncoding.transfer_function = JXL_TRANSFER_FUNCTION_SRGB;
            break;
        case CicpTransferCharacteristics::SmpteSt2084PQ:
            colorEncoding.transfer_function = JXL_TRANSFER_FUNCTION_PQ;
            break;
        case CicpTransferCharacteristics::AribStdB67Hlg:
            colorEncoding.transfer_function = JXL_TRANSFER_FUNCTION_HLG;
            break;
        default:
            return false;
        }

        return true;
    }

    bool ReportProgress(ProgressProc progressProc, int32_t progressPercentage)
    {
        bool shouldContinue = true;

        if (progressProc)
        {
            shouldContinue = progressProc(progressPercentage);
        }

        return shouldContinue;
    }
}

EncoderStatus EncoderWriteImage(
    const EncoderImageInfo* imageInfo,
    const EncoderOptions* options,
    const EncoderImageMetadata* metadata,
    EncoderInputChunkCallbacks* chunkCallbacks,
    IOCallbacks* callbacks,
    ErrorInfo* errorInfo,
    ProgressProc progressCallback)
{
    if (!imageInfo || !options || !chunkCallbacks || !callbacks || !metadata)
    {
        return EncoderStatus::NullParameter;
    }

    try
    {
        if (!ReportProgress(progressCallback, 0))
        {
            return EncoderStatus::UserCanceled;
        }

        auto runner = JxlResizableParallelRunnerMake(nullptr);

        JxlResizableParallelRunnerSetThreads(
            runner.get(),
            JxlResizableParallelRunnerSuggestThreads(imageInfo->width, imageInfo->height));

        auto enc = JxlEncoderMake(nullptr);

        if (JxlEncoderSetParallelRunner(
            enc.get(),
            JxlResizableParallelRunner,
            runner.get()) != JXL_ENC_SUCCESS)
        {
            SetErrorMessage(errorInfo, "JxlEncoderSetParallelRunner failed.");
            return EncoderStatus::EncodeError;
        }

        OutputProcessor outputProcessor(callbacks);

        if (JxlEncoderSetOutputProcessor(
            enc.get(),
            outputProcessor.ToJxlOutputProcessor()) != JXL_ENC_SUCCESS)
        {
            SetErrorMessage(errorInfo, "JxlEncoderSetOutputProcessor failed.");
            return EncoderStatus::EncodeError;
        }

        if (JxlEncoderUseBoxes(enc.get()) != JXL_ENC_SUCCESS)
        {
            SetErrorMessage(errorInfo, "JxlEncoderUseBoxes failed.");
            return EncoderStatus::EncodeError;
        }

        if (!ReportProgress(progressCallback, 5))
        {
            return EncoderStatus::UserCanceled;
        }

        JxlBasicInfo basicInfo;
        JxlEncoderInitBasicInfo(&basicInfo);

        basicInfo.xsize = imageInfo->width;
        basicInfo.ysize = imageInfo->height;
        basicInfo.bits_per_sample = 8;
        basicInfo.exponent_bits_per_sample = 0;
        basicInfo.uses_original_profile = options->lossless;
        basicInfo.alpha_exponent_bits = 0;
        basicInfo.alpha_premultiplied = false;

        switch (imageInfo->colorSpace)
        {
        case ImageColorSpace::Gray:
            basicInfo.num_color_channels = 1;
            break;
        case ImageColorSpace::Rgb:
            basicInfo.num_color_channels = 3;
            break;
        case ImageColorSpace::Cmyk:
        default:
            SetErrorMessage(errorInfo, "Unsupported input color space.");
            return EncoderStatus::EncodeError;
        }

        if (imageInfo->hasTransparency)
        {
            basicInfo.num_extra_channels = 1;
            basicInfo.alpha_bits = basicInfo.bits_per_sample;
        }
        else
        {
            basicInfo.num_extra_channels = 0;
            basicInfo.alpha_bits = 0;
        }

        JxlPixelFormat pixelFormat{};
        pixelFormat.num_channels = basicInfo.num_color_channels + basicInfo.num_extra_channels;
        pixelFormat.data_type = JXL_TYPE_UINT8;
        pixelFormat.endianness = JXL_NATIVE_ENDIAN;

        ChunkedFrameInputSource chunkedFrameInputSource(chunkCallbacks, pixelFormat);

        if (JxlEncoderSetBasicInfo(enc.get(), &basicInfo) != JXL_ENC_SUCCESS)
        {
            SetErrorMessage(errorInfo, "JxlEncoderSetBasicInfo failed.");
            return EncoderStatus::EncodeError;
        }

        if (!ReportProgress(progressCallback, 10))
        {
            return EncoderStatus::UserCanceled;
        }

        JxlColorEncoding cicpColorEncoding{};
        if (metadata->hasCicpColorInfo)
        {
            if (!BuildColorEncodingFromCicp(metadata, cicpColorEncoding))
            {
                // Failing loudly beats silently tagging the image as sRGB.
                SetErrorMessage(errorInfo, "BuildColorEncodingFromCicp failed.");
                return EncoderStatus::EncodeError;
            }

            if (JxlEncoderSetColorEncoding(enc.get(), &cicpColorEncoding) != JXL_ENC_SUCCESS)
            {
                SetErrorMessage(errorInfo, "JxlEncoderSetColorEncoding failed.");
                return EncoderStatus::EncodeError;
            }
        }
        else if (metadata->iccProfileSize > 0)
        {
            if (JxlEncoderSetICCProfile(
                enc.get(),
                metadata->iccProfile,
                metadata->iccProfileSize) != JXL_ENC_SUCCESS)
            {
                SetErrorMessage(errorInfo, "JxlEncoderSetICCProfile failed.");
                return EncoderStatus::EncodeError;
            }
        }
        else
        {
            JxlColorEncoding colorEncoding{};
            bool isGray = imageInfo->colorSpace == ImageColorSpace::Gray;

            JxlColorEncodingSetToSRGB(&colorEncoding, isGray);
            // Use the relative colorimetric intent to match the JPEG XL reference encoder (cjxl), which always
            // tags enumerated color spaces this way -- including sRGB -- and even rewrites a source profile's
            // perceptual intent to relative. The intent is largely moot for sRGB anyway (virtually every display
            // covers the gamut, so no gamut mapping occurs), but this keeps our output consistent with cjxl and
            // with the relative intent already used by the CICP path above.
            colorEncoding.rendering_intent = JXL_RENDERING_INTENT_RELATIVE;

            if (JxlEncoderSetColorEncoding(enc.get(), &colorEncoding) != JXL_ENC_SUCCESS)
            {
                SetErrorMessage(errorInfo, "JxlEncoderSetColorEncoding failed.");
                return EncoderStatus::EncodeError;
            }
        }

        if (metadata->exifSize > 0)
        {
            if (JxlEncoderAddBox(
                enc.get(),
                "Exif",
                metadata->exif,
                metadata->exifSize,
                JXL_FALSE) != JXL_ENC_SUCCESS)
            {
                SetErrorMessage(errorInfo, "JxlEncoderAddBox failed.");
                return EncoderStatus::EncodeError;
            }
        }

        if (metadata->xmpSize > 0)
        {
            if (JxlEncoderAddBox(
                enc.get(),
                "xml ",
                metadata->xmp,
                metadata->xmpSize,
                JXL_FALSE) != JXL_ENC_SUCCESS)
            {
                SetErrorMessage(errorInfo, "JxlEncoderAddBox failed.");
                return EncoderStatus::EncodeError;
            }
        }

        if (!ReportProgress(progressCallback, 25))
        {
            return EncoderStatus::UserCanceled;
        }

        JxlEncoderFrameSettings* frameSettings = JxlEncoderFrameSettingsCreate(enc.get(), nullptr);

        if (!frameSettings)
        {
            return EncoderStatus::OutOfMemory;
        }

        const uint32_t layerCount = imageInfo->layerCount;
        const EncoderLayerInfo* layers = imageInfo->layerInfo;
        const bool haveMultipleLayers = layerCount > 1;
        const uint32_t lastLayerIndex = layerCount - 1;
        const JpegXLRectInt32 imageBounds(0, 0, imageInfo->width, imageInfo->height);

        // We reserve the 30% to 90% range of the progress percentage
        // for frame encode progress reporting.

        constexpr double initialFrameProgressPercentage = 30;
        constexpr double maxFrameProgressPercentage = 90;
        constexpr double frameProgressPercentageRange = maxFrameProgressPercentage - initialFrameProgressPercentage;
        const double frameProgressStep = frameProgressPercentageRange / static_cast<double>(imageInfo->layerCount);
        double progress = initialFrameProgressPercentage;

        for (uint32_t i = 0; i < layerCount; i++)
        {
            if (!progressCallback(progress))
            {
                return EncoderStatus::UserCanceled;
            }
            progress += frameProgressStep;

            const EncoderLayerInfo& layer = layers[i];

            chunkedFrameInputSource.SetLayerIndex(layer.documentLayerIndex);

            const bool firstLayer = i == 0;

            if (haveMultipleLayers)
            {
                JxlFrameHeader frameHeader;
                JxlEncoderInitFrameHeader(&frameHeader);

                // In addition to its use for animations the duration field
                // has a few sentential values for other modes:
                // 0 - the frame is a layer.
                // 0xffffffff - the frame is a page in a multi-page image.
                //
                // We currently only support the multi-layer configuration.                
                frameHeader.duration = 0;

                // Layer cropping
                if (layer.bounds != imageBounds)
                {
                    frameHeader.layer_info.have_crop = JXL_TRUE;
                    frameHeader.layer_info.crop_x0 = layer.bounds.x;
                    frameHeader.layer_info.crop_y0 = layer.bounds.y;
                    frameHeader.layer_info.xsize = layer.bounds.width;
                    frameHeader.layer_info.ysize = layer.bounds.height;
                }

                if (!firstLayer && imageInfo->hasTransparency)
                {
                    // The blend mode options are only relevant for images with transparency.
                    // An image without transparency would have each layer replace the content
                    // of the ones below it.
                    switch (layer.blendMode)
                    {
                    case MappedPDNBlendMode::Additive:
                        // Experimental: It is not yet known how well this JXL blend mode
                        // would map to what PDN provides.
                        frameHeader.layer_info.blend_info.blendmode = JXL_BLEND_MULADD;
                        break;
                    case MappedPDNBlendMode::Normal:
                        frameHeader.layer_info.blend_info.blendmode = JXL_BLEND_BLEND;
                        break;
                    default:
                        SetErrorMessage(errorInfo, "Unsupported MappedPDNBlendMode value.");
                        return EncoderStatus::EncodeError;
                    }

                    // We only have one extra channel, which is index 0.
                    frameHeader.layer_info.blend_info.alpha = 0;
                }

                if (JxlEncoderSetFrameHeader(frameSettings, &frameHeader) != JXL_ENC_SUCCESS)
                {
                    SetErrorMessage(errorInfo, "JxlEncoderSetFrameHeader failed.");
                    return EncoderStatus::EncodeError;
                }

                const char* layerNameUTF8 = layer.nameUTF8;

                if (layerNameUTF8)
                {
                    if (JxlEncoderSetFrameName(frameSettings, layerNameUTF8) != JXL_ENC_SUCCESS)
                    {
                        SetErrorMessage(errorInfo, "JxlEncoderSetFrameName failed.");
                        return EncoderStatus::EncodeError;
                    }
                }
            }

            if (JxlEncoderSetFrameDistance(frameSettings, options->distance) != JXL_ENC_SUCCESS)
            {
                SetErrorMessage(errorInfo, "JxlEncoderOptionsSetDistance failed.");
                return EncoderStatus::EncodeError;
            }

            if (JxlEncoderSetFrameLossless(frameSettings, options->lossless) != JXL_ENC_SUCCESS)
            {
                SetErrorMessage(errorInfo, "JxlEncoderOptionsSetLossless failed.");
                return EncoderStatus::EncodeError;
            }

            if (JxlEncoderFrameSettingsSetOption(frameSettings, JXL_ENC_FRAME_SETTING_EFFORT, options->effort) != JXL_ENC_SUCCESS)
            {
                SetErrorMessage(errorInfo, "JxlEncoderOptionsSetEffort failed.");
                return EncoderStatus::EncodeError;
            }

            if (JxlEncoderAddChunkedFrame(
                frameSettings,
                i == lastLayerIndex,
                chunkedFrameInputSource.ToJxlChunkedFrameInputSource()) != JXL_ENC_SUCCESS)
            {
                EncoderStatus status = outputProcessor.GetWriteStatus();

                if (status == EncoderStatus::Ok)
                {
                    SetErrorMessage(errorInfo, "JxlEncoderAddChunkedFrame failed.");
                    status = EncoderStatus::EncodeError;
                }

                return status;
            }
        }

        JxlEncoderCloseInput(enc.get());

        EncoderStatus status = outputProcessor.GetWriteStatus();

        if (status != EncoderStatus::Ok)
        {
            return status;
        }

        if (!ReportProgress(progressCallback, 95))
        {
            return EncoderStatus::UserCanceled;
        }

        if (JxlEncoderFlushInput(enc.get()) != JXL_ENC_SUCCESS)
        {
            status = outputProcessor.GetWriteStatus();

            if (status != EncoderStatus::Ok)
            {
                return status;
            }
            else
            {
                SetErrorMessage(errorInfo, "JxlEncoderFlushInput failed.");
                return EncoderStatus::EncodeError;
            }
        }
    }
    catch (const std::bad_alloc&)
    {
        return EncoderStatus::OutOfMemory;
    }
    catch (...)
    {
        return EncoderStatus::EncodeError;
    }

    return EncoderStatus::Ok;
}
