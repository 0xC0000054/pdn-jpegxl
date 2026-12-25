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
using System.Runtime.InteropServices;

namespace JpegXLFileTypePlugin.Interop.Encoder
{
    internal unsafe class UnmanagedEncoderImageBuffer : EncoderImageBuffer
    {
        private void* buffer;

        public UnmanagedEncoderImageBuffer(nuint bufferSize,
                                           ChannelType type,
                                           RectInt32 cropBounds,
                                           int stride,
                                           nuint? extraChannelIndex) : base(bufferSize, type, cropBounds, stride, extraChannelIndex)
        {
            buffer = NativeMemory.Alloc(bufferSize);
        }

        public override void* GetBufferPointer()
        {
            return buffer;
        }

        protected override void Dispose(bool disposing)
        {
            if (buffer != null)
            {
                NativeMemory.Free(buffer);
                buffer = null;
            }
        }
    }
}
