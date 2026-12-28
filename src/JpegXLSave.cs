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

using JpegXLFileTypePlugin.Exif;
using JpegXLFileTypePlugin.Interop;
using JpegXLFileTypePlugin.Interop.Encoder;
using PaintDotNet;
using PaintDotNet.ComponentModel;
using PaintDotNet.FileTypes;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

using ExifColorSpace = JpegXLFileTypePlugin.Exif.ExifColorSpace;

namespace JpegXLFileTypePlugin
{
    internal static class JpegXLSave
    {
        public static void Save(IReadOnlyFileTypeDocument input,
                                Stream output,
                                ProgressEventHandler progressEventHandler,
                                int quality,
                                bool lossless,
                                int effort)
        {

            ProgressCallback? progressCallback = null;

            if (progressEventHandler != null)
            {
                progressCallback = new ProgressCallback(delegate (double progress)
                {
                    try
                    {
                        progressEventHandler.Invoke(null, new ProgressEventArgs(progress, true));
                        return true;
                    }
                    catch (OperationCanceledException)
                    {
                        return false;
                    }
                });
            }

            EncoderOptions options = new(quality, lossless, effort);
            EncoderImageMetadata metadata = CreateImageMetadata(input);

            if (input.PixelFormat == PixelFormats.Bgra32)
            {           
                using IReadOnlyFileTypeDocument<ColorBgra32> document = input.CreateRef<IReadOnlyFileTypeDocument<ColorBgra32>>();
                
                List<EncoderLayerInfo> layerInfo = GetLayers(document);

                JpegXLColorSpace colorSpace;
                bool hasTransparency;

                if (layerInfo.Count > 0)
                {
                    (colorSpace, hasTransparency) = AnalyzeDocument(document, layerInfo, metadata);
                }
                else
                {
                    // All layers are invisible or fully transparent.
                    // This is handled as an imaginary single layer that is fully transparent.
                    // EncoderInputChunkManager treats this as a special case and allocates an image buffer that is initialized to zero.
                    colorSpace = CanAutoConvertToGrayscale(metadata) ? JpegXLColorSpace.Gray : JpegXLColorSpace.Rgb;
                    hasTransparency = true;

                    SizeInt32 size = input.Size;
                    EncoderLayerInfo encoderLayerInfo = new(string.Empty,
                                                            MappedPDNBlendMode.Normal,
                                                            new JpegXLRectInt32(0, 0, size.Width, size.Height),
                                                            EncoderLayerInfo.BlankImageLayerIndex);

                    layerInfo.Add(encoderLayerInfo);
                }
                

                EncoderImageInfo imageInfo = new(input.Size, colorSpace, hasTransparency, layerInfo);

                JpegXLNative.SaveImage(document, imageInfo, options, metadata, progressCallback, output);
            }
            else
            {
                throw new FormatException("Only Bgra32 documents are supported.");
            }
        }

        private static bool CanAutoConvertToGrayscale(EncoderImageMetadata metadata)
        {
            // Don't auto-convert images with a color profile (ICC or CICP) to gray scale.
            // The image's profile is RGB, and RGB profiles should not be used with a gray scale image.
            return metadata.iccProfile.IsEmpty && !metadata.hasCicpColorInfo;
        }

        private static EncoderImageMetadata CreateImageMetadata(IReadOnlyFileTypeDocument input)
        {
            byte[]? exifBytes = null;
            byte[]? iccProfileBytes = null;
            byte[]? xmpBytes = null;
            CicpColorSpace? cicpColorSpace = null;
            ExifColorSpace exifColorSpace;

            using IColorContext colorContext = input.GetColorContext();

            // Prefer compact CICP code points, but only when they reproduce the color context exactly.
            // This keeps standard wide-gamut spaces losslessly tagged while preserving the exact ICC
            // profile for anything that does not round-trip (e.g. Adobe RGB, or an off-standard variant of
            // a standard space, where writing CICP could shift some pixels).
            // CanCreateColorContext filters out code points that cannot be expressed as an ICC profile
            // (PQ/HLG transfers, non-identity matrix, narrow range), which a profile's embedded cicp tag
            // could otherwise carry through the exact match.
            if (colorContext.TryGetCicpColorSpaceExact(out CicpColorSpace cicp) &&
                cicp != CicpColorSpaces.Srgb &&
                cicp.CanCreateColorContext &&
                IsNativeExpressible(cicp))
            {
                cicpColorSpace = cicp;
                exifColorSpace = ExifColorSpace.Uncalibrated;
            }
            else if (colorContext.Type != ColorContextType.ExifColorSpace ||
                colorContext.ExifColorSpace != PaintDotNet.Imaging.ExifColorSpace.Srgb)
            {
                // We do not set an ICC profile for sRGB images as JpegXL can signal that
                // using its built-in color space encoding, and sRGB is the default for
                // images without an ICC profile.
                iccProfileBytes = colorContext.GetProfileBytes().ToArray();
                exifColorSpace = (iccProfileBytes.Length > 0) ? ExifColorSpace.Uncalibrated : ExifColorSpace.Srgb;
            }
            else
            {
                exifColorSpace = ExifColorSpace.Srgb;
            }

            Dictionary<ExifPropertyPath, ExifValue>? propertyItems = GetExifMetadataFromDocument(input);

            if (propertyItems != null)
            {
                propertyItems.Remove(ExifPropertyKeys.Image.InterColorProfile.Path);

                if (exifColorSpace == ExifColorSpace.Uncalibrated)
                {
                    // Remove the InteroperabilityIndex and related tags, these tags should
                    // not be written if the image has a non-sRGB color space (ICC or CICP).
                    propertyItems.Remove(ExifPropertyKeys.Interop.InteroperabilityIndex.Path);
                    propertyItems.Remove(ExifPropertyKeys.Interop.InteroperabilityVersion.Path);
                }

                exifBytes = new ExifWriter(input.Size, propertyItems, exifColorSpace).CreateExifBlob();
            }

            XmpPacket? xmpPacket = input.Metadata.Xmp.XmpPacket;

            if (xmpPacket != null)
            {
                string xmpPacketAsString = xmpPacket.ToString(XmpPacketWrapperType.ReadOnly);

                xmpBytes = Encoding.UTF8.GetBytes(xmpPacketAsString);
            }

            return new EncoderImageMetadata(exifBytes, iccProfileBytes, xmpBytes, cicpColorSpace);
        }

        // Whether the native encoder can build a JxlColorEncoding for this CICP color space.
        // Kept in sync with BuildColorEncodingFromCicp in the native JxlEncoder.
        private static bool IsNativeExpressible(CicpColorSpace cicp)
        {
            bool primariesExpressible = cicp.ColorPrimaries 
                is CicpColorPrimaries.Bt709
                or CicpColorPrimaries.Bt2020
                or CicpColorPrimaries.Smpte431
                or CicpColorPrimaries.Smpte432;

            bool transferExpressible = cicp.TransferCharacteristics 
                is CicpTransferCharacteristics.Bt709
                or CicpTransferCharacteristics.Bt601
                or CicpTransferCharacteristics.Bt2020TenBit
                or CicpTransferCharacteristics.Bt2020TwelveBit
                or CicpTransferCharacteristics.Linear
                or CicpTransferCharacteristics.Srgb
                or CicpTransferCharacteristics.SmpteSt2084PQ
                or CicpTransferCharacteristics.AribStdB67Hlg;

            return primariesExpressible && transferExpressible;
        }

        private static Dictionary<ExifPropertyPath, ExifValue>? GetExifMetadataFromDocument(IReadOnlyFileTypeDocument doc)
        {
            Dictionary<ExifPropertyPath, ExifValue> items = new();

            foreach (ExifPropertyItem property in doc.Metadata.Exif.Items)
            {
                items.TryAdd(property.Path, property.Value);
            }

            return items.Count == 0 ? null : items;
        }

        private static (JpegXLColorSpace, bool hasTransparency) AnalyzeDocument(IReadOnlyFileTypeDocument<ColorBgra32> document,
                                                                                IReadOnlyList<EncoderLayerInfo> encoderLayerInfos,
                                                                                EncoderImageMetadata metadata)
        {
            bool gray = true;
            bool hasTransparency = false;

            IReadOnlyFileTypeLayerList<ColorBgra32> layerList = document.Layers;

            foreach (EncoderLayerInfo info in encoderLayerInfos)
            {
                IReadOnlyFileTypeLayer<ColorBgra32> layer = layerList[info.DocumentLayerIndex];

                using (IFileTypeBitmapSource<ColorBgra32> bitmap = layer.GetBitmap())
                {
                    using (IFileTypeBitmapLock<ColorBgra32> bitmapLock = bitmap.Lock())
                    {
                        RegionPtr<ColorBgra32> region = bitmapLock.AsRegionPtr();

                        foreach (RegionRowPtr<ColorBgra32> row in region.Rows)
                        {
                            foreach (ColorBgra32 pixel in row)
                            {
                                if (!(pixel.R == pixel.G && pixel.G == pixel.B))
                                {
                                    gray = false;
                                }

                                if (pixel.A < 255)
                                {
                                    hasTransparency = true;
                                }
                            }
                        }
                    }
                }
            }

            if (gray && CanAutoConvertToGrayscale(metadata))
            {
                return (JpegXLColorSpace.Gray, hasTransparency);
            }
            else
            {
                return (JpegXLColorSpace.Rgb, hasTransparency);
            }
        }

        private static List<EncoderLayerInfo> GetLayers(IReadOnlyFileTypeDocument<ColorBgra32> document)
        { 
            List<EncoderLayerInfo> infos = [];

            IReadOnlyFileTypeLayerList<ColorBgra32> layers = document.Layers;

            for (int i = 0; i < layers.Count; i++)
            {
                IReadOnlyFileTypeLayer<ColorBgra32> layer = layers[i];

                // As a file size optimization, we skip layers that
                // are invisible or fully transparent.
                if (!layer.Visible || IsFullyTransparent(layer))
                {
                    continue;
                }

                MappedPDNBlendMode blendMode = layer.BlendMode switch
                {
                    LayerBlendMode.Additive => MappedPDNBlendMode.Additive,
                    _ => MappedPDNBlendMode.Normal,
                };

                SizeInt32 layerSize = layer.Size;

                EncoderLayerInfo layerInfo = new(layer.Name,
                                                 blendMode,
                                                 new JpegXLRectInt32(0, 0, layerSize.Width, layerSize.Height),
                                                 i);

                infos.Add(layerInfo);
            }

            return infos;

            static bool IsFullyTransparent(IReadOnlyFileTypeLayer<ColorBgra32> layer)
            {
                using (IFileTypeBitmapSource<ColorBgra32> bitmap = layer.GetBitmap())
                {
                    using (IFileTypeBitmapLock<ColorBgra32> bitmapLock = bitmap.Lock())
                    {
                        RegionPtr<ColorBgra32> region = bitmapLock.AsRegionPtr();

                        foreach (var row in region.Rows)
                        {
                            foreach (var pixel in row)
                            {
                                if (pixel.A > 0)
                                {
                                    return false;
                                }
                            }
                        }
                    }
                }

                return true;
            }
        }
    }
}
