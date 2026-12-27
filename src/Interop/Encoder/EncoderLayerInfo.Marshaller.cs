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
    internal sealed partial class EncoderLayerInfo
    {
        internal static unsafe class Marshaller
        {
            // This must be kept in sync with EncoderLayerInfo in JxlEncoderTypes.h
            internal struct Native
            {
                public byte* nameUTF8;
                public MappedPDNBlendMode blendMode;
                public JpegXLRectInt32 bounds;
                public int documentLayerIndex;
            }

            public static Native ConvertToUnmanaged(EncoderLayerInfo managed)
            {
                return new Native()
                {
                    nameUTF8 = string.IsNullOrWhiteSpace(managed.Name) ? null : Utf8StringMarshaller.ConvertToUnmanaged(managed.Name),
                    blendMode = managed.BlendMode,
                    bounds = managed.Bounds,
                    documentLayerIndex = managed.DocumentLayerIndex
                };
            }

            public static void Free(Native native)
            {
                if (native.nameUTF8 != null)
                {
                    Utf8StringMarshaller.Free(native.nameUTF8);
                }
            }
        }
    }
}
