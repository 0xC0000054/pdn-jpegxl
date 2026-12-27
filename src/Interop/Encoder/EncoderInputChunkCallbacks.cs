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
using System.Runtime.InteropServices;

namespace JpegXLFileTypePlugin.Interop.Encoder
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal unsafe delegate void* GetColorChannelDataAtDelegate(int layerIndex,
                                                                 nuint cropX,
                                                                 nuint cropY,
                                                                 nuint cropWidth,
                                                                 nuint cropHeight,
                                                                 nuint* rowOffset);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal unsafe delegate void* GetExtraChannelDataAtDelegate(int layerIndex,
                                                                 nuint extraChannelIndex,
                                                                 nuint cropX,
                                                                 nuint cropY,
                                                                 nuint cropWidth,
                                                                 nuint cropHeight,
                                                                 nuint* rowOffset);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal unsafe delegate void ReleaseBufferDelegate(void* buffer);

    [StructLayout(LayoutKind.Sequential)]
    internal struct EncoderInputChunkCallbacks
    {
        public nint GetColorChannelDataAt;
        public nint GetExtraChannelDataAt;
        public nint ReleaseBuffer;
    }
}
