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

#include "ChunkedFrameInputSource.h"

ChunkedFrameInputSource::ChunkedFrameInputSource(EncoderInputChunkCallbacks* callbacks, JxlPixelFormat pixelFormat)
    : callbacks(callbacks), pixelFormat(pixelFormat), layerIndex(0)
{
}

JxlChunkedFrameInputSource ChunkedFrameInputSource::ToJxlChunkedFrameInputSource()
{
    JxlChunkedFrameInputSource inputSource{};

    inputSource.opaque = this;
    inputSource.get_color_channels_pixel_format = GetColorChannelsPixelFormatStatic;
    inputSource.get_extra_channel_pixel_format = GetExtraChannelsPixelFormatStatic;
    inputSource.get_color_channel_data_at = GetColorChannelDataAtStatic;
    inputSource.get_extra_channel_data_at = GetExtraChannelDataAtStatic;
    inputSource.release_buffer = ReleaseBufferStatic;

    return inputSource;
}

void ChunkedFrameInputSource::SetLayerIndex(int32_t index)
{
    layerIndex = index;
}

void ChunkedFrameInputSource::GetColorChannelsPixelFormatStatic(void* opaque, JxlPixelFormat* pixelFormat)
{
    static_cast<ChunkedFrameInputSource*>(opaque)->GetColorChannelsPixelFormat(pixelFormat);
}

void ChunkedFrameInputSource::GetExtraChannelsPixelFormatStatic(void* opaque, size_t extraChannelIndex, JxlPixelFormat* pixelFormat)
{
    static_cast<ChunkedFrameInputSource*>(opaque)->GetExtraChannelsPixelFormat(extraChannelIndex, pixelFormat);
}

const void* ChunkedFrameInputSource::GetColorChannelDataAtStatic(void* opaque, size_t xpos, size_t ypos, size_t xsize, size_t ysize, size_t* rowOffset)
{
    return static_cast<ChunkedFrameInputSource*>(opaque)->GetColorChannelDataAt(xpos, ypos, xsize, ysize, rowOffset);
}

const void* ChunkedFrameInputSource::GetExtraChannelDataAtStatic(void* opaque, size_t extraChannelIndex, size_t xpos, size_t ypos, size_t xsize, size_t ysize, size_t* rowOffset)
{
    return static_cast<ChunkedFrameInputSource*>(opaque)->GetExtraChannelDataAt(extraChannelIndex, xpos, ypos, xsize, ysize, rowOffset);
}

void ChunkedFrameInputSource::ReleaseBufferStatic(void* opaque, const void* buffer)
{
    return static_cast<ChunkedFrameInputSource*>(opaque)->ReleaseBuffer(buffer);
}

void ChunkedFrameInputSource::GetColorChannelsPixelFormat(JxlPixelFormat* pixelFormat) const
{
    *pixelFormat = this->pixelFormat;
}

void ChunkedFrameInputSource::GetExtraChannelsPixelFormat(size_t extraChannelIndex, JxlPixelFormat* pixelFormat) const
{
    *pixelFormat = this->pixelFormat;
}

const void* ChunkedFrameInputSource::GetColorChannelDataAt(size_t xpos, size_t ypos, size_t xsize, size_t ysize, size_t* rowOffset) const
{
    return callbacks->GetColorChannelDataAt(layerIndex, xpos, ypos, xsize, ysize, rowOffset);
}

const void* ChunkedFrameInputSource::GetExtraChannelDataAt(size_t extraChannelIndex, size_t xpos, size_t ypos, size_t xsize, size_t ysize, size_t* rowOffset) const
{
    return callbacks->GetExtraChannelDataAt(layerIndex, extraChannelIndex, xpos, ypos, xsize, ysize, rowOffset);
}

void ChunkedFrameInputSource::ReleaseBuffer(const void* buffer) const
{
    callbacks->ReleaseBuffer(buffer);
}
