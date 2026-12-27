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

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Native = JpegXLFileTypePlugin.Interop.Encoder.EncoderLayerInfo.Marshaller.Native;

namespace JpegXLFileTypePlugin.Interop.Encoder
{
    internal static unsafe class EncoderLayerInfoArrayMarshaller
    {
        public static Native* ConvertToUnmanaged(IReadOnlyList<EncoderLayerInfo> managed)
        {
            Native* native = (Native*)NativeMemory.AllocZeroed((uint)sizeof(Native) * (uint)managed.Count);

            try
            {
                for (int i = 0; i < managed.Count; i++)
                {
                    native[i] = EncoderLayerInfo.Marshaller.ConvertToUnmanaged(managed[i]);
                }
            }
            catch (Exception)
            {
                // The generated stub only calls Free after ConvertToUnmanaged returns successfully,
                // so any earlier allocations would leak if a later Alloc throws.
                Free(native, (uint)managed.Count);
                throw;
            }

            return native;
        }

        public static void Free(Native* array, uint elementCount)
        {
            if (array != null)
            {
                for (uint i = 0; i < elementCount; i++)
                {
                    EncoderLayerInfo.Marshaller.Free(array[i]);
                }

                NativeMemory.Free(array);
            }
        }
    }
}
