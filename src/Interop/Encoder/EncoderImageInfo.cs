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

using PaintDotNet.Rendering;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace JpegXLFileTypePlugin.Interop.Encoder
{
    [NativeMarshalling(typeof(Marshaller))]
    [StructLayout(LayoutKind.Sequential)]
    internal sealed partial class EncoderImageInfo
    {
        public readonly uint width;
        public readonly uint height;
        public readonly JpegXLColorSpace colorSpace;
        public readonly bool hasTransparency;
        public readonly IReadOnlyList<EncoderLayerInfo> encoderLayerInfo;

        public EncoderImageInfo(SizeInt32 size,
                                JpegXLColorSpace colorSpace,
                                bool hasTransparency,
                                IReadOnlyList<EncoderLayerInfo> encoderLayerInfo)
        {
            width = (uint)size.Width;
            height = (uint)size.Height;
            this.colorSpace = colorSpace;
            this.hasTransparency = hasTransparency;
            this.encoderLayerInfo = encoderLayerInfo;
        }
    }
}
