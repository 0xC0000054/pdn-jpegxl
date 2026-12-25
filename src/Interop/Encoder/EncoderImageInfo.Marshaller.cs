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

using System.Runtime.InteropServices.Marshalling;

namespace JpegXLFileTypePlugin.Interop.Encoder
{
    internal sealed partial class EncoderImageInfo
    {
        [CustomMarshaller(typeof(EncoderImageInfo), MarshalMode.ManagedToUnmanagedIn, typeof(Marshaller))]
        internal static class Marshaller
        {
            internal struct Native
            {
                public uint width;
                public uint height;
                public JpegXLColorSpace colorSpace;
                public byte hasTransparency;
            }

            public static Native ConvertToUnmanaged(EncoderImageInfo managed)
            {
                return new Native
                {
                    width = managed.width,
                    height = managed.height,
                    colorSpace = managed.colorSpace,
                    hasTransparency = (byte)(managed.hasTransparency ? 1 : 0),
                };
            }
        }
    }
}
