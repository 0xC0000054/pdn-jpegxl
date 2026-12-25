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
using JpegXLFileTypePlugin.Interop.Decoder;
using PaintDotNet;
using PaintDotNet.FileTypes;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace JpegXLFileTypePlugin
{
    internal static class JpegXLLoad
    {
        public static IFileTypeDocument Load(IFileTypeDocumentFactory factory, Stream input, IImagingFactory imagingFactory)
        {
            byte[] data = new byte[input.Length];
            input.ReadExactly(data, 0, data.Length);

            using (DecoderImage decoderImage = new(imagingFactory))
            {
                JpegXLNative.LoadImage(data, decoderImage);

                IReadOnlyList<DecoderLayerData> layers = decoderImage.Layers;

                if (layers.Count == 0)
                {
                    throw new FormatException("The image has no data.");
                }

                (IFileTypeDocument document, bool requiresCicpColorTransform) = CreateDocumentWithMetadata(factory,
                                                                                                           imagingFactory,
                                                                                                           decoderImage);

                foreach (var layer in layers)
                {
                    using IFileTypeBitmapLayer bitmapLayer = document.CreateBitmapLayer();
                    document.Layers.Add(bitmapLayer);
                    WriteLayerData(document, requiresCicpColorTransform, bitmapLayer, decoderImage, layer); 
                }

                return document;
            }
        }

        private static (IFileTypeDocument document, bool requiresCicpColorTransform) CreateDocumentWithMetadata(IFileTypeDocumentFactory factory,
                                                                                                                IImagingFactory imagingFactory,
                                                                                                                DecoderImage decoderImage)
        {
            IColorContext? documentColorContext;
            PixelFormat documentPixelFormat = decoderImage.NativePixelFormat;

            bool requiresCicpColorTransform;

            bool isHdrDocument = false;
            float? contentMaxLuminanceNits = null;

            CicpColorSpace? cicpColorSpace = decoderImage.CicpColorSpace;
 
            if (decoderImage.IsHdr)
            {
                CicpColorSpace cicp = cicpColorSpace!.Value;

                if (decoderImage.ChannelRepresentation == JpegXLImageChannelRepresentation.Uint8)
                {
                    throw new FormatException("HDR images with 8-bit color channels are not supported.");
                }

                // Decode the HDR (PQ/HLG) content to linear-light and keep it as an HDR document, instead of
                // flattening it to SDR at load. The output is tagged with the linearized form of the gamut-
                // appropriate working space (e.g. BT.2020 -> BT.2020 linear), and the document is flagged as
                // HDR so Paint.NET tone-maps it when importing as or exporting to SDR.
                using IColorContext recommendedColorContext = imagingFactory.CreateColorContext(cicp.RecommendedColorSpace);
                documentColorContext = imagingFactory.TryCreateLinearizedColorContext(recommendedColorContext);
                // If for some reason the color context can't be linearized (shouldn't be possible), fallback to scRGB.
                documentColorContext ??= imagingFactory.CreateColorContext(CicpColorSpaces.ScRgb);

                isHdrDocument = true;
                // The JPEG XL intensity target is the peak content luminance (like an AVIF MaxCLL). Use it as the
                // content light level when it is a specific HDR value; the PQ default of 10000 nits (the container
                // maximum, not the actual content peak) is treated as unknown so that Paint.NET measures the peak
                // itself.
                float intensityTarget = decoderImage.IntensityTargetNits;
                if (intensityTarget > 0.0f && intensityTarget < 10000.0f)
                {
                    contentMaxLuminanceNits = intensityTarget;
                }
                // HDR images always use Rgba128Float.
                documentPixelFormat = PixelFormats.Rgba128Float;
                requiresCicpColorTransform = true;
            }
            else if (cicpColorSpace.HasValue &&
                cicpColorSpace.Value.CanCreateColorContext &&
                factory.SupportedPixelFormats.Contains(documentPixelFormat))
            {
                // SDR CICP + CanCreateColorContext: the pixels are already in this color space, so just tag them
                // with a matching color profile synthesized from the CICP code points.
                documentColorContext = imagingFactory.CreateColorContext(cicpColorSpace.Value);
                requiresCicpColorTransform = false;
            }
            else if (cicpColorSpace.HasValue &&
                cicpColorSpace.Value.CanColorTransformFrom &&
                factory.SupportedPixelFormats.Contains(documentPixelFormat))
            {
                // SDR CICP + CanColorTransformFrom: the pixels need to be transformed to a color space that is ICC compatible.
                // This shouldn't happen in practice, but I'm including this for robustness.
                documentColorContext = imagingFactory.CreateColorContext(cicpColorSpace.Value.RecommendedColorSpace);
                requiresCicpColorTransform = true;
            }
            else if (factory.SupportedPixelFormats.Contains(documentPixelFormat))
            {
                // Gray (KnownColorProfile), an embedded ICC profile, or an untagged image: use whatever
                // color context the decoder produced. This also covers CMYK (converted to RGB earlier).
                documentColorContext = decoderImage.TryGetColorContext();
                requiresCicpColorTransform = false;
            }
            else
            {
                if (cicpColorSpace.HasValue)
                {
                    throw new FormatException($"Unsupported format: {decoderImage.ColorSpace}, {decoderImage.ChannelRepresentation}, CICP: {cicpColorSpace.Value}");
                }
                else
                {
                    throw new FormatException($"Unsupported format: {decoderImage.ColorSpace}, {decoderImage.ChannelRepresentation}");
                }
            }

            IFileTypeDocument document = factory.CreateDocument(decoderImage.Width, decoderImage.Height, documentPixelFormat);

            ExifValueCollection? exifValues = decoderImage.TryGetExif();
            if (exifValues != null)
            {
                using (var exifTx = document.Metadata.Exif.CreateTransaction())
                {
                    exifTx.SetItems(exifValues);
                }
            }

            XmpPacket? xmpPacket = decoderImage.GetXmp();
            using (var xmpTx = document.Metadata.Xmp.CreateTransaction())
            {
                xmpTx.XmpPacket = xmpPacket;
            }

            if (documentColorContext is not null)
            {
                document.SetColorContext(documentColorContext);
            }

            if (isHdrDocument)
            {
                using (var hdrTx = document.Metadata.Hdr.CreateTransaction())
                {
                    hdrTx.IsHdrDocument = true;

                    // From the JPEG XL intensity target, when it was a specific value; otherwise null so
                    // Paint.NET measures the content peak itself. SceneReferredSdrWhiteLevelNits keeps its
                    // default (80 nits).
                    hdrTx.ContentMaxLuminanceNits = contentMaxLuminanceNits;
                }
            }

            documentColorContext?.Dispose();

            return (document, requiresCicpColorTransform);
        }

        private static void WriteLayerData(IReadOnlyFileTypeDocument readOnlyFileTypeDocument,
                                           bool requiresCicpColorTransform,
                                           IFileTypeBitmapLayer bitmapLayer,
                                           DecoderImage decoderImage,
                                           DecoderLayerData decoderLayerData)
        {
            IBitmap decoderLayerBitmap = decoderLayerData.Color;

            IBitmapSource bitmapLayerSource;

            if (requiresCicpColorTransform)
            {
                CicpColorSpace cicp = decoderImage.CicpColorSpace!.Value;

                // HDR or SDR CICP + CanColorTransformFrom: Convert the image to
                // the document's PixelFormat with CICP + the document's IColorContext.

                using IColorContext documentColorContext = readOnlyFileTypeDocument.GetColorContext();

                bitmapLayerSource = decoderLayerBitmap.CreateColorTransformer(cicp,
                                                                              documentColorContext,
                                                                              readOnlyFileTypeDocument.PixelFormat);
            }
            else
            {
                // SDR CICP + CanCreateColorContext, gray (KnownColorProfile), an embedded ICC profile,
                // or an untagged image: use whatever color context the decoder produced.
                // This also covers CMYK (converted to RGB earlier).

                bitmapLayerSource = decoderLayerBitmap.CreateRef();
            }

            if (!string.IsNullOrWhiteSpace(decoderLayerData.Name))
            {
                bitmapLayer.Name = decoderLayerData.Name;
            }

            bitmapLayer.BlendMode = decoderLayerData.BlendMode;

            using IFileTypeBitmapSink bitmapLayerSink = bitmapLayer.GetBitmap();

            if (decoderLayerData.DestinationOffset != Point2Int32.Zero)
            {
                bitmapLayerSink.WriteSource(decoderLayerData.DestinationOffset, bitmapLayerSource);
            }
            else
            {
                bitmapLayerSink.WriteSource(bitmapLayerSource);
            }

            bitmapLayerSource.Dispose();
        }
    }
}
