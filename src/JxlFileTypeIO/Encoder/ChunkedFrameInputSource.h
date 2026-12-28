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
 
#pragma once
#include "JxlEncoderTypes.h"
#include "jxl/encode.h"

class ChunkedFrameInputSource
{
public:
    ChunkedFrameInputSource(EncoderInputChunkCallbacks* callbacks, JxlPixelFormat pixelFormat);

    JxlChunkedFrameInputSource ToJxlChunkedFrameInputSource();

    void SetLayerIndex(int32_t index);

private:
    static void GetColorChannelsPixelFormatStatic(void* opaque, JxlPixelFormat* pixelFormat);
    static void GetExtraChannelsPixelFormatStatic(void* opaque, size_t extraChannelIndex, JxlPixelFormat* pixelFormat);
    static const void* GetColorChannelDataAtStatic(
        void* opaque,
        size_t xpos,
        size_t ypos,
        size_t xsize,
        size_t ysize,
        size_t* rowOffset);
    static const void* GetExtraChannelDataAtStatic(
        void* opaque,
        size_t extraChannelIndex,
        size_t xpos,
        size_t ypos,
        size_t xsize,
        size_t ysize,
        size_t* rowOffset);
    static void ReleaseBufferStatic(void* opaque, const void* buffer);

    void GetColorChannelsPixelFormat(JxlPixelFormat* pixelFormat) const;
    void GetExtraChannelsPixelFormat(size_t extraChannelIndex, JxlPixelFormat* pixelFormat) const;
    const void* GetColorChannelDataAt(
        size_t xpos,
        size_t ypos,
        size_t xsize,
        size_t ysize,
        size_t* rowOffset) const;
    const void* GetExtraChannelDataAt(
        size_t extraChannelIndex,
        size_t xpos,
        size_t ypos,
        size_t xsize,
        size_t ysize,
        size_t* rowOffset) const;
    void ReleaseBuffer(const void* buffer) const;

    EncoderInputChunkCallbacks* callbacks;
    JxlPixelFormat pixelFormat;
    int32_t layerIndex;
};
