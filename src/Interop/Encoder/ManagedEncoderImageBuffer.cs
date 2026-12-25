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
using System.Buffers;
using System.Runtime.InteropServices;

namespace JpegXLFileTypePlugin.Interop.Encoder
{
    internal sealed class ManagedEncoderImageBuffer : EncoderImageBuffer
    {
        private readonly byte[] rentedBuffer;
        private readonly GCHandle handle;

        public ManagedEncoderImageBuffer(nuint bufferSize,
                                         ChannelType type,
                                         RectInt32 cropBounds,
                                         int stride,
                                         nuint? extraChannelIndex) : base(bufferSize, type, cropBounds, stride, extraChannelIndex)
        {
            rentedBuffer = ArrayPool<byte>.Shared.Rent(checked((int)bufferSize));
            handle = GCHandle.Alloc(rentedBuffer, GCHandleType.Pinned);
        }

        public override unsafe void* GetBufferPointer()
        {
            return (void*)handle.AddrOfPinnedObject();
        }

        protected override void Dispose(bool disposing)
        {
            handle.Free();

            if (disposing)
            {
                ArrayPool<byte>.Shared.Return(rentedBuffer);
            }
        }
    }
}
