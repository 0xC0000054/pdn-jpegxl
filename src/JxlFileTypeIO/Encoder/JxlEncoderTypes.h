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

#pragma once

#include "Common.h"

enum class EncoderStatus : int32_t
{
    Ok,
    NullParameter,
    OutOfMemory,
    UserCanceled,
    EncodeError,
    WriteError
};

struct EncoderOptions
{
    float distance;
    int32_t effort;
    bool lossless;
};

struct EncoderLayerInfo
{
    char* nameUTF8;
    MappedPDNBlendMode blendMode;
    JpegXLRectInt32 bounds;
    // The index of the layer in the Paint.NET document.
    // This allows invisible layers to be skipped.
    int32_t documentLayerIndex;
};

struct EncoderImageInfo
{
    uint32_t width;
    uint32_t height;
    ImageColorSpace colorSpace;
    uint32_t layerCount;
    EncoderLayerInfo* layerInfo;
    bool hasTransparency;
};

struct EncoderImageMetadata
{
    uint8_t* exif;
    size_t exifSize;
    uint8_t* iccProfile;
    size_t iccProfileSize;
    uint8_t* xmp;
    size_t xmpSize;
    // The image color space as CICP code points (ITU-T H.273). When hasCicpColorInfo is true these are used
    // to build an enumerated JxlColorEncoding, in preference to an embedded ICC profile.
    bool hasCicpColorInfo;
    uint8_t cicpColorPrimaries;
    uint8_t cicpTransferCharacteristics;
    uint8_t cicpMatrixCoefficients;
    uint8_t cicpVideoFullRangeFlag;
};

typedef bool(__stdcall* ProgressProc)(int32_t progressPrecentage);

// The I/O Callbacks return a Windows HRESULT, we do not include Windows.h
// in this header to avoid naming conflicts with method names in other files.

typedef int32_t(__stdcall* WriteCallback)(const uint8_t* buffer, size_t sizeInBytes);
typedef int32_t(__stdcall* SeekCallback)(uint64_t position);

struct IOCallbacks
{
    WriteCallback Write;
    SeekCallback Seek;
};

typedef void* (__stdcall* EncoderGetColorChannelDataAt)(
    int32_t layerIndex,
    size_t cropX,
    size_t cropY,
    size_t cropWidth,
    size_t cropHeight,
    size_t* rowOffset);
typedef void* (__stdcall* EncoderGeExtraChannelDataAt)(
    int32_t layerIndex,
    size_t extraChannelIndex,
    size_t cropX,
    size_t cropY,
    size_t cropWidth,
    size_t cropHeight,
    size_t* rowOffset);
typedef void (__stdcall* EncoderReleaseBuffer)(const void* buffer);

struct EncoderInputChunkCallbacks
{
    EncoderGetColorChannelDataAt GetColorChannelDataAt;
    EncoderGeExtraChannelDataAt GetExtraChannelDataAt;
    EncoderReleaseBuffer ReleaseBuffer;
};
