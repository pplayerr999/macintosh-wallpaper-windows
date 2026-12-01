using System;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;

namespace MacintoshWallpaper
{
    /// <summary>
    /// Session-scoped zero-allocation Seqlock BGRA8 shared-memory frame mailbox for Windhawk LogonUI.exe mod.
    /// Layout:
    ///   [0x00..0x3F] 64-byte cache-line-aligned Seqlock Header ("MWL1", v1)
    ///   [0x40......] Top-down B8G8R8A8_UNORM pixels (Width * Height * 4 bytes)
    /// </summary>
    public unsafe sealed class LockScreenBridge : IDisposable
    {
        public const uint MagicValue = 0x314C574D; // 'MWL1' little-endian
        public const uint ProtocolVersion = 1;
        public const int HeaderBytes = 64;
        public const int MaxWidth = 2560;
        public const int MaxHeight = 1440;

        public const uint FlagEnabled = 1u << 0;
        public const uint FlagSessionLocked = 1u << 1;
        public const uint FlagPaused = 1u << 2;

        [StructLayout(LayoutKind.Explicit, Size = 64)]
        public struct FrameHeader
        {
            [FieldOffset(0x00)] public int Sequence;          // Odd = writing, Even (>0) = valid committed frame
            [FieldOffset(0x04)] public uint Magic;            // 0x314C574D ('MWL1')
            [FieldOffset(0x08)] public uint Version;          // 1
            [FieldOffset(0x0C)] public int Width;             // Frame width (even, <= 2560)
            [FieldOffset(0x10)] public int Height;            // Frame height (even, <= 1440)
            [FieldOffset(0x14)] public int Stride;            // Width * 4
            [FieldOffset(0x18)] public uint ProducerPid;      // MacintoshWallpaper.exe PID
            [FieldOffset(0x1C)] public uint Flags;            // Bitmask: FlagEnabled | FlagSessionLocked | FlagPaused
            [FieldOffset(0x20)] public ulong HeartbeatTick64; // GetTickCount64() ms
            [FieldOffset(0x28)] public ulong FrameNumber;     // Monotonic published frame counter
            [FieldOffset(0x30)] public uint PayloadBytes;     // Width * Height * 4
            [FieldOffset(0x34)] public uint Reserved0;
            [FieldOffset(0x38)] public ulong Reserved1;
        }

        [DllImport("kernel32.dll")]
        private static extern bool ProcessIdToSessionId(uint dwProcessId, out uint pSessionId);

        [DllImport("kernel32.dll")]
        public static extern ulong GetTickCount64();

        public readonly int Width;
        public readonly int Height;
        public readonly uint SessionId;
        public readonly string MapName;
        public readonly string EventName;

        private readonly uint _pid;
        private readonly int _payloadBytes;
        private MemoryMappedFile _mmf;
        private MemoryMappedViewAccessor _accessor;
        private byte* _basePtr;
        private EventWaitHandle _frameEvent;
        private int _sequence;
        private ulong _frameNumber;
        private bool _disposed;

        public static uint GetCurrentSessionId()
        {
            uint pid = (uint)Process.GetCurrentProcess().Id;
            uint sid;
            return ProcessIdToSessionId(pid, out sid) ? sid : 0u;
        }

        public static string GetMapName(uint sessionId)
        {
            return "Local\\MacintoshWallpaper.LockScreen.v1." + sessionId;
        }

        public static string GetEventName(uint sessionId)
        {
            return "Local\\MacintoshWallpaper.LockScreen.Event.v1." + sessionId;
        }

        public static void ComputeBridgeDimensions(int screenW, int screenH, out int outW, out int outH)
        {
            int sw = Math.Max(320, screenW);
            int sh = Math.Max(180, screenH);
            double scale = Math.Min(1.0, Math.Min((double)MaxWidth / sw, (double)MaxHeight / sh));
            outW = Math.Max(320, ((int)Math.Round(sw * scale)) & ~1);
            outH = Math.Max(180, ((int)Math.Round(sh * scale)) & ~1);
        }

        public LockScreenBridge(int screenW, int screenH)
        {
            ComputeBridgeDimensions(screenW, screenH, out Width, out Height);
            _payloadBytes = Width * Height * 4;
            _pid = (uint)Process.GetCurrentProcess().Id;
            SessionId = GetCurrentSessionId();
            MapName = GetMapName(SessionId);
            EventName = GetEventName(SessionId);

            long totalCapacity = HeaderBytes + (long)(MaxWidth * MaxHeight * 4);
            OpenSharedResources(totalCapacity);
        }

        private void OpenSharedResources(long capacity)
        {
            try
            {
                MemoryMappedFileSecurity mmfSec = new MemoryMappedFileSecurity();
                SecurityIdentifier systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                SecurityIdentifier adminSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                SecurityIdentifier currentUser = WindowsIdentity.GetCurrent().User;

                mmfSec.AddAccessRule(new AccessRule<MemoryMappedFileRights>(systemSid, MemoryMappedFileRights.Read, AccessControlType.Allow));
                mmfSec.AddAccessRule(new AccessRule<MemoryMappedFileRights>(adminSid, MemoryMappedFileRights.FullControl, AccessControlType.Allow));
                if (currentUser != null)
                    mmfSec.AddAccessRule(new AccessRule<MemoryMappedFileRights>(currentUser, MemoryMappedFileRights.FullControl, AccessControlType.Allow));

                _mmf = MemoryMappedFile.CreateOrOpen(
                    MapName, capacity, MemoryMappedFileAccess.ReadWrite,
                    MemoryMappedFileOptions.None, mmfSec, HandleInheritability.None);
            }
            catch
            {
                _mmf = MemoryMappedFile.CreateOrOpen(MapName, capacity, MemoryMappedFileAccess.ReadWrite);
            }

            _accessor = _mmf.CreateViewAccessor(0, HeaderBytes + _payloadBytes, MemoryMappedFileAccess.ReadWrite);
            _accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref _basePtr);

            try
            {
                EventWaitHandleSecurity evtSec = new EventWaitHandleSecurity();
                SecurityIdentifier systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                SecurityIdentifier currentUser = WindowsIdentity.GetCurrent().User;
                evtSec.AddAccessRule(new EventWaitHandleAccessRule(systemSid, EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify, AccessControlType.Allow));
                if (currentUser != null)
                    evtSec.AddAccessRule(new EventWaitHandleAccessRule(currentUser, EventWaitHandleRights.FullControl, AccessControlType.Allow));

                bool createdNew;
                _frameEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName, out createdNew, evtSec);
            }
            catch
            {
                _frameEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
            }

            // Initialize clean header state (Sequence = 0 until first complete frame is published)
            FrameHeader* hdr = (FrameHeader*)_basePtr;
            *hdr = new FrameHeader
            {
                Sequence = 0,
                Magic = MagicValue,
                Version = ProtocolVersion,
                Width = Width,
                Height = Height,
                Stride = Width * 4,
                ProducerPid = _pid,
                Flags = FlagEnabled,
                HeartbeatTick64 = GetTickCount64(),
                FrameNumber = 0,
                PayloadBytes = (uint)_payloadBytes
            };
            Thread.MemoryBarrier();
        }

        public void PublishFrame(IntPtr srcData, int srcRowPitch, int width, int height, uint flags)
        {
            if (_disposed || _basePtr == null || srcData == IntPtr.Zero) return;
            if (width != Width || height != Height) return;

            int rowBytes = width * 4;
            if (srcRowPitch < rowBytes) return;

            FrameHeader* hdr = (FrameHeader*)_basePtr;
            int oddSeq = (_sequence & ~1) + 1;
            if (oddSeq <= 0) oddSeq = 1;

            // 1. Enter odd sequence (signals active write to Seqlock readers)
            Volatile.Write(ref hdr->Sequence, oddSeq);
            Thread.MemoryBarrier();

            // 2. Write header metadata
            hdr->Magic = MagicValue;
            hdr->Version = ProtocolVersion;
            hdr->Width = width;
            hdr->Height = height;
            hdr->Stride = rowBytes;
            hdr->ProducerPid = _pid;
            hdr->Flags = flags | FlagEnabled;
            hdr->HeartbeatTick64 = GetTickCount64();
            hdr->FrameNumber = ++_frameNumber;
            hdr->PayloadBytes = (uint)_payloadBytes;

            // 3. Copy top-down BGRA8 pixels
            byte* dstBase = _basePtr + HeaderBytes;
            byte* srcBase = (byte*)srcData;
            if (srcRowPitch == rowBytes)
            {
                Buffer.MemoryCopy(srcBase, dstBase, _payloadBytes, _payloadBytes);
            }
            else
            {
                for (int y = 0; y < height; y++)
                {
                    Buffer.MemoryCopy(srcBase + (long)y * srcRowPitch, dstBase + (long)y * rowBytes, rowBytes, rowBytes);
                }
            }

            // 4. Commit even sequence & wake LogonUI reader immediately
            Thread.MemoryBarrier();
            _sequence = oddSeq + 1;
            Volatile.Write(ref hdr->Sequence, _sequence);
            Thread.MemoryBarrier();

            if (_frameEvent != null)
            {
                try { _frameEvent.Set(); } catch { }
            }
        }

        public void TouchHeartbeat(uint flags)
        {
            if (_disposed || _basePtr == null) return;
            FrameHeader* hdr = (FrameHeader*)_basePtr;
            Volatile.Write(ref hdr->Flags, flags | FlagEnabled);
            Volatile.Write(ref hdr->HeartbeatTick64, GetTickCount64());
        }

        public static bool TryReadSnapshot(out FrameHeader header, out byte[] pixels)
        {
            header = default(FrameHeader);
            pixels = null;
            uint sid = GetCurrentSessionId();
            try
            {
                using (MemoryMappedFile mmf = MemoryMappedFile.OpenExisting(GetMapName(sid), MemoryMappedFileRights.Read))
                using (MemoryMappedViewAccessor acc = mmf.CreateViewAccessor(0, HeaderBytes + MaxWidth * MaxHeight * 4, MemoryMappedFileAccess.Read))
                {
                    byte* ptr = null;
                    acc.SafeMemoryMappedViewHandle.AcquirePointer(ref ptr);
                    try
                    {
                        for (int attempt = 0; attempt < 6; attempt++)
                        {
                            int seq1 = Volatile.Read(ref ((FrameHeader*)ptr)->Sequence);
                            if (seq1 <= 0 || (seq1 & 1) != 0)
                            {
                                Thread.SpinWait(64);
                                continue;
                            }
                            Thread.MemoryBarrier();
                            FrameHeader h = *(FrameHeader*)ptr;
                            if (h.Magic != MagicValue || h.Version != ProtocolVersion ||
                                h.Width <= 0 || h.Width > MaxWidth || h.Height <= 0 || h.Height > MaxHeight ||
                                h.PayloadBytes != (uint)(h.Width * h.Height * 4))
                            {
                                return false;
                            }

                            byte[] buf = new byte[h.PayloadBytes];
                            fixed (byte* dst = buf)
                            {
                                Buffer.MemoryCopy(ptr + HeaderBytes, dst, buf.Length, buf.Length);
                            }
                            Thread.MemoryBarrier();
                            int seq2 = Volatile.Read(ref ((FrameHeader*)ptr)->Sequence);
                            if (seq1 == seq2)
                            {
                                header = h;
                                pixels = buf;
                                return true;
                            }
                        }
                    }
                    finally
                    {
                        if (ptr != null) acc.SafeMemoryMappedViewHandle.ReleasePointer();
                    }
                }
            }
            catch { }
            return false;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (_basePtr != null)
            {
                try
                {
                    FrameHeader* hdr = (FrameHeader*)_basePtr;
                    Volatile.Write(ref hdr->Flags, 0u);
                    Volatile.Write(ref hdr->HeartbeatTick64, 0UL);
                    Thread.MemoryBarrier();
                    if (_frameEvent != null) _frameEvent.Set();
                }
                catch { }

                try { _accessor.SafeMemoryMappedViewHandle.ReleasePointer(); } catch { }
                _basePtr = null;
            }

            if (_accessor != null) { try { _accessor.Dispose(); } catch { } _accessor = null; }
            if (_mmf != null) { try { _mmf.Dispose(); } catch { } _mmf = null; }
            if (_frameEvent != null) { try { _frameEvent.Dispose(); } catch { } _frameEvent = null; }
        }
    }
}
