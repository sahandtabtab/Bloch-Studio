using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Bloch
{
    // One synchronous Media Foundation sink per export, owned by the render worker.
    // Input is an opaque top-down BGRX bitmap. Windows converts it to the encoder format.
    sealed class VideoWriter : IDisposable
    {
        readonly int stride, bytes;
        int stream;
        bool started;
        ISinkWriter writer;

        public VideoWriter(string path, int width, int height, FramePlan plan)
        {
            stride = width * 4;
            bytes = stride * height;
            try
            {
                MFStartup(0x00020070, 0);
                started = true;
                MFCreateSinkWriterFromURL(path, IntPtr.Zero, IntPtr.Zero, out writer);
                IMediaType type;
                MFCreateMediaType(out type);
                try
                {
                    Configure(type, width, height, plan, true);
                    writer.AddStream(type, out stream);
                }
                finally { Marshal.ReleaseComObject(type); }

                MFCreateMediaType(out type);
                try
                {
                    Configure(type, width, height, plan, false);
                    writer.SetInputMediaType(stream, type, IntPtr.Zero);
                }
                finally { Marshal.ReleaseComObject(type); }
                writer.BeginWriting();
            }
            catch (Exception ex)
            {
                Dispose();
                throw new IOException("Windows could not start the H.264 encoder. Check that Media Foundation is available, " +
                    "try a smaller size or use a PNG sequence. " + ex.Message, ex);
            }
        }

        static long Pair(int upper, int lower) { return ((long)upper << 32) | (uint)lower; }

        static long FrameRate(FramePlan plan)
        {
            // Use the reduced rational rate for the entire clip, including fractional fps.
            long numerator = plan.Count * TimeSpan.TicksPerSecond, denominator = plan.Ticks(plan.Count);
            long a = numerator, b = denominator;
            while (b != 0) { long remainder = a % b; a = b; b = remainder; }
            numerator /= a;
            denominator /= a;
            if (numerator > int.MaxValue || denominator > int.MaxValue)
                return Pair((int)Math.Round(plan.Rate * 1000000), 1000000);
            return Pair((int)numerator, (int)denominator);
        }

        static void Configure(IMediaType type, int width, int height, FramePlan plan, bool output)
        {
            var major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
            var video = new Guid("73646976-0000-0010-8000-00aa00389b71");
            var subtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
            var format = new Guid(output ? "34363248-0000-0010-8000-00aa00389b71" : "00000016-0000-0010-8000-00aa00389b71");
            var size = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
            var rate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
            var aspect = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
            var interlace = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
            type.SetGUID(ref major, ref video);
            type.SetGUID(ref subtype, ref format);
            type.SetUINT64(ref size, Pair(width, height));
            type.SetUINT64(ref rate, FrameRate(plan));
            type.SetUINT64(ref aspect, Pair(1, 1));
            type.SetUINT32(ref interlace, 2); // progressive
            if (output)
            {
                var bitrate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
                type.SetUINT32(ref bitrate, (int)Numbers.Clamp(width * height * plan.Rate * .25, 500000, 50000000));
            }
            else
            {
                var rowSize = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
                type.SetUINT32(ref rowSize, width * 4);
            }
        }

        public void Frame(BitmapSource image, long start, long duration)
        {
            IMediaBuffer buffer;
            MFCreateMemoryBuffer(bytes, out buffer);
            try
            {
                IntPtr ptr;
                int capacity, used;
                buffer.Lock(out ptr, out capacity, out used);
                try { image.CopyPixels(Int32Rect.Empty, ptr, capacity, stride); }
                finally { buffer.Unlock(); }
                buffer.SetCurrentLength(bytes);
                ISample sample;
                MFCreateSample(out sample);
                try
                {
                    sample.AddBuffer(buffer);
                    sample.SetSampleTime(start);
                    sample.SetSampleDuration(duration);
                    writer.WriteSample(stream, sample);
                }
                finally { Marshal.ReleaseComObject(sample); }
            }
            finally { Marshal.ReleaseComObject(buffer); }
        }

        public void Finish() { writer.FinalizeWriting(); }

        public void Dispose()
        {
            if (writer != null) { Marshal.ReleaseComObject(writer); writer = null; }
            if (started) { MFShutdown(); started = false; }
        }

        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)]
        static extern void MFStartup(int version, int flags);
        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)]
        static extern void MFShutdown();
        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)]
        static extern void MFCreateMediaType(out IMediaType type);
        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)]
        static extern void MFCreateMemoryBuffer(int bytes, out IMediaBuffer buffer);
        [DllImport("mfplat.dll", ExactSpelling = true, PreserveSig = false)]
        static extern void MFCreateSample(out ISample sample);
        [DllImport("mfreadwrite.dll", ExactSpelling = true, PreserveSig = false, CharSet = CharSet.Unicode)]
        static extern void MFCreateSinkWriterFromURL(string path, IntPtr byteStream, IntPtr attributes, out ISinkWriter writer);

        // Only invoked methods need signatures. The other declarations preserve the
        // native COM vtable order, including all inherited IMFAttributes slots.
        [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISinkWriter
        {
            void AddStream(IMediaType type, out int index);
            void SetInputMediaType(int index, IMediaType type, IntPtr parameters);
            void BeginWriting();
            void WriteSample(int index, ISample sample);
            void SendStreamTick(); void PlaceMarker(); void NotifyEndOfSegment(); void Flush();
            void FinalizeWriting();
        }

        [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMediaBuffer
        {
            void Lock(out IntPtr data, out int capacity, out int used);
            void Unlock();
            void GetCurrentLength();
            void SetCurrentLength(int length);
        }

        [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMediaType
        {
            void GetItem(); void GetItemType(); void CompareItem(); void Compare();
            void GetUINT32(); void GetUINT64(); void GetDouble(); void GetGUID();
            void GetStringLength(); void GetString(); void GetAllocatedString();
            void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
            void SetItem(); void DeleteItem(); void DeleteAllItems();
            void SetUINT32(ref Guid key, int value);
            void SetUINT64(ref Guid key, long value);
            void SetDouble();
            void SetGUID(ref Guid key, ref Guid value);
        }

        [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISample
        {
            void GetItem(); void GetItemType(); void CompareItem(); void Compare();
            void GetUINT32(); void GetUINT64(); void GetDouble(); void GetGUID();
            void GetStringLength(); void GetString(); void GetAllocatedString();
            void GetBlobSize(); void GetBlob(); void GetAllocatedBlob(); void GetUnknown();
            void SetItem(); void DeleteItem(); void DeleteAllItems();
            void SetUINT32(); void SetUINT64(); void SetDouble(); void SetGUID();
            void SetString(); void SetBlob(); void SetUnknown(); void LockStore(); void UnlockStore();
            void GetCount(); void GetItemByIndex(); void CopyAllItems();
            void GetSampleFlags(); void SetSampleFlags(); void GetSampleTime();
            void SetSampleTime(long time);
            void GetSampleDuration();
            void SetSampleDuration(long duration);
            void GetBufferCount(); void GetBufferByIndex(); void ConvertToContiguousBuffer();
            void AddBuffer(IMediaBuffer buffer);
        }
    }
}
