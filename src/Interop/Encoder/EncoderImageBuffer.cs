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

using PaintDotNet;
using PaintDotNet.Rendering;

namespace JpegXLFileTypePlugin.Interop.Encoder
{
    internal abstract unsafe class EncoderImageBuffer : Disposable
    {
        protected EncoderImageBuffer(nuint bufferSize,
                                     ChannelType type,
                                     RectInt32 cropBounds,
                                     int stride,
                                     nuint? extraChannelIndex)
        {
            BufferSize = bufferSize;
            Type = type;
            CropBounds = cropBounds;
            Stride = stride;
            ExtraChannelIndex = extraChannelIndex;
        }

        internal enum ChannelType
        { 
            Color,
            Extra
        }

        public nuint BufferSize { get; }

        public ChannelType Type { get; }

        public RectInt32 CropBounds { get; }

        public nuint? ExtraChannelIndex { get; }

        public int Width => CropBounds.Width;

        public int Height => CropBounds.Height;

        public int Stride { get; }

        public RegionPtr<T> AsRegionPtr<T>() where T : unmanaged
        {
            return new RegionPtr<T>(this, (T*)GetBufferPointer(), Width, Height, Stride);
        }

        public abstract void* GetBufferPointer();

        protected abstract override void Dispose(bool disposing);
    }
}
