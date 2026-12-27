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
using PaintDotNet.FileTypes;
using PaintDotNet.Imaging;
using PaintDotNet.Rendering;
using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace JpegXLFileTypePlugin.Interop.Encoder
{
    internal sealed unsafe class EncoderInputChunkManager : IDisposable
    {
        private readonly Dictionary<nint, EncoderImageBuffer> buffers;
        private readonly IReadOnlyFileTypeDocument<ColorBgra32> document;
        private readonly EncoderImageInfo imageInfo;
        private readonly int bytesPerPixel;

        private readonly GetColorChannelDataAtDelegate getColorChannelDataAtDelegate;
        private readonly GetExtraChannelDataAtDelegate getExtraChannelDataAtDelegate;
        private readonly ReleaseBufferDelegate releaseBufferDelegate;

        public EncoderInputChunkManager(IReadOnlyFileTypeDocument<ColorBgra32> compositeRegion, EncoderImageInfo imageInfo)
        {
            buffers = [];
            this.document = compositeRegion;
            this.imageInfo = imageInfo;

            bytesPerPixel = (this.imageInfo.colorSpace, this.imageInfo.hasTransparency) switch
            {
                (JpegXLColorSpace.Gray, false) => 1,
                (JpegXLColorSpace.Gray, true) => 2,
                (JpegXLColorSpace.Rgb, false) => 3,
                (JpegXLColorSpace.Rgb, true) => 4,
                _ => throw new InvalidOperationException($"Unsupported pixel format: ({imageInfo.colorSpace}, {imageInfo.hasTransparency})."),
            };
            getColorChannelDataAtDelegate = GetColorChannelDataAt;
            getExtraChannelDataAtDelegate = GetExtraChannelDataAt;
            releaseBufferDelegate = ReleaseBuffer;
        }

        public ExceptionDispatchInfo? ExceptionInfo { get; private set; }

        public void Dispose()
        {
            foreach (var buffer in buffers)
            {
                buffer.Value.Dispose();
            }
            buffers.Clear();
        }

        public EncoderInputChunkCallbacks GetEncoderInputChunkCallbacks()
        {
            return new EncoderInputChunkCallbacks()
            {
                GetColorChannelDataAt = Marshal.GetFunctionPointerForDelegate(getColorChannelDataAtDelegate),
                GetExtraChannelDataAt = Marshal.GetFunctionPointerForDelegate(getExtraChannelDataAtDelegate),
                ReleaseBuffer = Marshal.GetFunctionPointerForDelegate(releaseBufferDelegate),
            };
        }

        private void* GetColorChannelDataAt(int layerIndex,
                                            nuint cropX,
                                            nuint cropY,
                                            nuint cropWidth,
                                            nuint cropHeight,
                                            nuint* rowOffset)
        {
            return GetChannelDataAt(EncoderImageBuffer.ChannelType.Color,
                                    null,
                                    layerIndex,
                                    cropX,
                                    cropY,
                                    cropWidth,
                                    cropHeight,
                                    rowOffset);
        }

        private void* GetExtraChannelDataAt(int layerIndex,
                                            nuint extraChannelIndex,
                                            nuint cropX,
                                            nuint cropY,
                                            nuint cropWidth,
                                            nuint cropHeight,
                                            nuint* rowOffset)
        {
            return GetChannelDataAt(EncoderImageBuffer.ChannelType.Extra,
                                    extraChannelIndex,
                                    layerIndex,
                                    cropX,
                                    cropY,
                                    cropWidth,
                                    cropHeight,
                                    rowOffset);
        }

        private void ReleaseBuffer(void* buffer)
        {
            nint key = (nint)buffer;

            if (buffers.TryGetValue(key, out EncoderImageBuffer? encoderImageBuffer))
            {
                encoderImageBuffer.Dispose();
                buffers.Remove(key);
            }
        }

        private void* GetChannelDataAt(EncoderImageBuffer.ChannelType channelType,
                                       nuint? extraChannelIndex,
                                       int layerIndex,
                                       nuint cropX,
                                       nuint cropY,
                                       nuint cropWidth,
                                       nuint cropHeight,
                                       nuint* rowOffset)
        {

            try
            {
                RectInt32 roi = new(checked((int)cropX), checked((int)cropY), checked((int)cropWidth), checked((int)cropHeight));

                EncoderImageBuffer encoderImageBuffer = CreateBuffer(channelType, extraChannelIndex, roi);
                void* bufferPtr = encoderImageBuffer.GetBufferPointer();

                try
                {
                    buffers.Add((nint)bufferPtr, encoderImageBuffer);
                }
                catch (Exception)
                {
                    encoderImageBuffer.Dispose();
                    throw;
                }

                if (layerIndex == EncoderLayerInfo.BlankImageLayerIndex)
                {
                    // A special case where all layers in the input document
                    // are invisible or fully transparent.
                    // This is handled as an imaginary single layer of a grayscale + alpha
                    // or RGB + alpha image that is fully transparent.
                    NativeMemory.Clear(bufferPtr, encoderImageBuffer.BufferSize);
                }
                else
                {
                    IReadOnlyFileTypeLayer<ColorBgra32> layer = document.Layers[layerIndex];

                    using (IFileTypeBitmapSource<ColorBgra32> bitmap = layer.GetBitmap())
                    {
                        using (IFileTypeBitmapLock<ColorBgra32> bitmapLock = bitmap.Lock())
                        {
                            RegionPtr<ColorBgra32> croppedSource = bitmapLock.AsRegionPtr().Slice(roi);

                            switch (imageInfo.colorSpace, imageInfo.hasTransparency)
                            {
                                case (JpegXLColorSpace.Gray, false):
                                    WriteSourceDataGray(croppedSource, encoderImageBuffer);
                                    break;
                                case (JpegXLColorSpace.Gray, true):
                                    WriteSourceDataGrayAlpha(croppedSource, encoderImageBuffer);
                                    break;
                                case (JpegXLColorSpace.Rgb, false):
                                    WriteSourceDataRgb(croppedSource, encoderImageBuffer);
                                    break;
                                case (JpegXLColorSpace.Rgb, true):
                                    WriteSourceDataRgba(croppedSource, encoderImageBuffer);
                                    break;
                                default:
                                    throw new InvalidOperationException($"Unsupported pixel format: ({imageInfo.colorSpace}, {imageInfo.hasTransparency}).");
                            }
                        }
                    }                    
                }

                *rowOffset = (uint)encoderImageBuffer.Stride;

                return bufferPtr;
            }
            catch (Exception ex)
            {
                ExceptionInfo = ExceptionDispatchInfo.Capture(ex);
                return null;
            }
        }

        private static void WriteSourceDataGray(RegionPtr<ColorBgra32> croppedSource, EncoderImageBuffer output)
        {
            // Extract the blue channel, for grayscale it doesn't matter which color channel we use.
            PixelKernels.ExtractChannel(output.AsRegionPtr<byte>(), croppedSource, 0);
        }

        private static void WriteSourceDataGrayAlpha(RegionPtr<ColorBgra32> croppedSource, EncoderImageBuffer output)
        {
            RegionPtr<ColorGenericXY16> destRegion = output.AsRegionPtr<ColorGenericXY16>();

            for (int y = 0; y < croppedSource.Height; y++)
            {
                RegionRowPtr<ColorBgra32> srcRow = croppedSource.Rows[y];
                RegionRowPtr<ColorGenericXY16> destRow = destRegion.Rows[y];

                for (int x = 0; x < croppedSource.Width; x++)
                {
                    ColorBgra32 source = srcRow[x];
                    ref ColorGenericXY16 dest = ref destRow[x];

                    // For grayscale it doesn't matter which color channel we use.

                    dest.X = source.B;
                    dest.Y = source.A;
                }
            }
        }

        private static void WriteSourceDataRgb(RegionPtr<ColorBgra32> croppedSource, EncoderImageBuffer output)
        {
            RegionPtr<ColorRgb24> destRegion = output.AsRegionPtr<ColorRgb24>();

            for (int y = 0; y < croppedSource.Height; y++)
            {
                RegionRowPtr<ColorBgra32> srcRow = croppedSource.Rows[y];
                RegionRowPtr<ColorRgb24> destRow = destRegion.Rows[y];

                for (int x = 0; x < croppedSource.Width; x++)
                {
                    ColorBgra32 source = srcRow[x];
                    ref ColorRgb24 dest = ref destRow[x];

                    dest.R = source.R;
                    dest.G = source.G;
                    dest.B = source.B;
                }
            }
        }

        private static void WriteSourceDataRgba(RegionPtr<ColorBgra32> croppedSource, EncoderImageBuffer output)
        {
            PixelKernels.ConvertBgra32ToRgba32(output.AsRegionPtr<ColorRgba32>(), croppedSource);
        }

        private EncoderImageBuffer CreateBuffer(EncoderImageBuffer.ChannelType channelType,
                                                nuint? extraChannelIndex,
                                                RectInt32 roi)
        {
            const nuint MaxManagedBufferLength = 1024 * 1024; // 1 MB

            int stride = checked(roi.Width * bytesPerPixel);
            nuint bufferSize = (nuint)(uint)stride * (uint)roi.Height;

            if (bufferSize <= MaxManagedBufferLength)
            {
                return new ManagedEncoderImageBuffer(bufferSize, channelType, roi, stride, extraChannelIndex);
            }
            else
            {
                return new UnmanagedEncoderImageBuffer(bufferSize, channelType, roi, stride, extraChannelIndex);
            }
        }
    }
}
