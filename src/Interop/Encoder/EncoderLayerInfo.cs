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

namespace JpegXLFileTypePlugin.Interop.Encoder
{
    internal sealed partial class EncoderLayerInfo
    {
        /// <summary>
        /// Used to signal an image with no pixel data.
        /// <para>
        /// This would occur in edge cases, such as when
        /// all layers in a document are invisible.
        /// </para>
        /// </summary>
        public const int BlankImageLayerIndex = -1;

        public EncoderLayerInfo(string name,
                                MappedPDNBlendMode blendMode,
                                JpegXLRectInt32 bounds,
                                int documentLayerIndex)
        {
            Name = name;
            BlendMode = blendMode;
            Bounds = bounds;
            DocumentLayerIndex = documentLayerIndex;
        }

        public string Name { get; }

        public MappedPDNBlendMode BlendMode { get; }

        public JpegXLRectInt32 Bounds { get; }

        public int DocumentLayerIndex { get; }
    }
}
