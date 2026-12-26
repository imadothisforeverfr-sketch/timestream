// Timestream - 3.0.3: a small recorder for replays (and anything else in the game's window).
// Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved. Not open source: see LICENSE.txt.
//
//   Only parts that Windows has: the window picture (Windows.Graphics.Capture, the way recorders and video calls take it), the video encoder of
//   the graphics card (MediaTranscoder, H.264) and the sound of one program (WASAPI process loopback, so no voice chat gets in).
//   The picture stays on the graphics card from the window to the encoder. The game is not opened, hooked or changed.
//   Runs only between Start and Stop. One recording at a time.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using Windows.Foundation;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

namespace RivalsCompanion
{
    internal sealed class Rec303
    {
        // ------------------------------------------------------------ Windows, by hand
        [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr sw, uint flags, IntPtr levels, uint n, uint sdk, out IntPtr device, IntPtr level, IntPtr context);
        [DllImport("d3d11.dll")] static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi, out IntPtr inspectable);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("mmdevapi.dll", CharSet = CharSet.Unicode)] static extern int ActivateAudioInterfaceAsync(string path, ref Guid iid, IntPtr args, IActDone done, out IActOp op);

        [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IItemInterop { IntPtr CreateForWindow(IntPtr window, ref Guid iid); }
        [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IActDone { void ActivateCompleted(IActOp op); }
        [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IActOp { void GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object it); }
        [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAgile { }
        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            [PreserveSig] int Initialize(int share, uint flags, long buffer, long period, ref WaveFormat f, IntPtr session);
            [PreserveSig] int GetBufferSize(out uint n); [PreserveSig] int GetStreamLatency(out long l); [PreserveSig] int GetCurrentPadding(out uint n);
            [PreserveSig] int IsFormatSupported(int share, ref WaveFormat f, IntPtr closest); [PreserveSig] int GetMixFormat(out IntPtr f); [PreserveSig] int GetDevicePeriod(out long d, out long m);
            [PreserveSig] int Start(); [PreserveSig] int Stop(); [PreserveSig] int Reset(); [PreserveSig] int SetEventHandle(IntPtr h);
            [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }
        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioCapture { [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong pos, out ulong qpc); [PreserveSig] int ReleaseBuffer(uint frames); [PreserveSig] int GetNextPacketSize(out uint n); }
        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct WaveFormat { public ushort Tag, Ch; public uint Rate, Bytes; public ushort Align, Bits, Extra; }
        sealed class ActDone : IActDone, IAgile { public readonly ManualResetEvent Ev = new ManualResetEvent(false); public void ActivateCompleted(IActOp op) { Ev.Set(); } }

        // ------------------------------------------------------------ state
        const int Rate = 48000, Chunk = 960, Buffers = 8;   // 20 ms of sound at a time
        sealed class Shot { public Direct3D11CaptureFrame F; public int Refs = 1; }   // 1 = it is the newest picture
        sealed class Want { public MediaStreamSourceSampleRequest R; public MediaStreamSourceSampleRequestDeferral D; public bool Video; }
        readonly object gate = new object(); readonly List<Want> wants = new List<Want>();
        IDirect3DDevice dev; GraphicsCaptureItem item; Direct3D11CaptureFramePool pool; GraphicsCaptureSession session; IntPtr hwnd; Shot last;
        readonly MemoryStream pcm = new MemoryStream(); long pcmRead, soundAt, videoAt; IAudioClient ac; IAudioCapture cap; readonly Stopwatch clock = new Stopwatch(); volatile bool stop; Thread pump, main; int fps;
        public string Path { get; private set; } public string Error { get; private set; } public bool Sound { get; private set; }
        public int Lines = 1080; public bool WantSound = true; public int Width { get; private set; } public int Height { get; private set; } public int Fresh; public int Packets, Loudest;   // Loudest: of the game's sound so far, 0 to 32767
        public long Shown { get { return videoAt; } }
        public double Seconds { get { return clock.Elapsed.TotalSeconds; } }
        public bool Running { get; private set; }
        public event Action<Rec303> Done;   // on another thread: finished, failed or the window closed

        internal static bool Supported { get { try { return GraphicsCaptureSession.IsSupported(); } catch { return false; } } }
        // 1080 lines at most, even numbers, about 0.08 bit per pixel: 10 Mbit/s for 1080p60, 750 MB for 10 minutes
        internal static uint[] SizeFor(int w, int h, int lines = 1080) { double k = h > lines ? (double)lines / h : 1; return new[] { (uint)(Math.Round(w * k / 2) * 2), (uint)(Math.Round(h * k / 2) * 2) }; }
        internal static uint Bits(uint w, uint h, int fps) { return (uint)Math.Max(2000000, w * (double)h * fps * 0.08); }

        public void Start(IntPtr window, string path, int framesPerSecond)
        {
            if (Running) throw new InvalidOperationException("already recording"); hwnd = window; Path = path; fps = framesPerSecond; Running = true;
            main = new Thread(Work) { IsBackground = true, Name = "recorder" }; main.SetApartmentState(ApartmentState.MTA); main.Start();
        }
        public void Stop() { stop = true; }
        public bool Wait(int ms) { return main == null || main.Join(ms); }

        void Work()
        {
            try
            {
                Open(); Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
                var folder = StorageFolder.GetFolderFromPathAsync(System.IO.Path.GetDirectoryName(Path)).AsTask().Result; var file = folder.CreateFileAsync(System.IO.Path.GetFileName(Path), CreationCollisionOption.ReplaceExisting).AsTask().Result;
                var vd = new VideoStreamDescriptor(VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, (uint)Width, (uint)Height)); vd.EncodingProperties.FrameRate.Numerator = (uint)fps; vd.EncodingProperties.FrameRate.Denominator = 1;
                var ad = Sound ? new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(Rate, 2, 16)) : null; var src = Sound ? new MediaStreamSource(vd, ad) : new MediaStreamSource(vd); src.BufferTime = TimeSpan.Zero;
                src.Starting += (s, e) => e.Request.SetActualStartPosition(TimeSpan.Zero);
                src.SampleRequested += (s, e) => { var w = new Want { R = e.Request, D = e.Request.GetDeferral(), Video = e.Request.StreamDescriptor is VideoStreamDescriptor }; lock (gate) wants.Add(w); };
                var size = SizeFor(Width, Height, Lines); var p = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p); p.Video.Width = size[0]; p.Video.Height = size[1]; p.Video.FrameRate.Numerator = (uint)fps; p.Video.FrameRate.Denominator = 1; p.Video.Bitrate = Bits(size[0], size[1], fps);
                if (Sound) p.Audio = AudioEncodingProperties.CreateAac(Rate, 2, 160000); else p.Audio = null;
                using (var o = file.OpenAsync(FileAccessMode.ReadWrite).AsTask().Result)
                {
                    var t = new MediaTranscoder { HardwareAccelerationEnabled = true, AlwaysReencode = true }; var ready = t.PrepareMediaStreamSourceTranscodeAsync(src, o, p).AsTask().Result;
                    if (!ready.CanTranscode) throw new InvalidOperationException("Windows can't make this video: " + ready.FailureReason);
                    if (ac != null) ac.Start(); clock.Start(); pump = new Thread(Pump) { IsBackground = true, Name = "recorder pump", Priority = ThreadPriority.AboveNormal }; pump.Start();
                    ready.TranscodeAsync().AsTask().Wait();
                }
            }
            catch (Exception ex) { var e = ex; while (e is AggregateException && e.InnerException != null) e = e.InnerException; Error = e.Message; }
            finally
            {
                stop = true; clock.Stop(); if (pump != null) pump.Join(2000); Close(); Running = false; var d = Done; if (d != null) try { d(this); } catch { }
            }
        }

        void Open()
        {
            IntPtr d3, dxgi, insp; Check(D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out d3, IntPtr.Zero, IntPtr.Zero)); var iid = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            try { Check(Marshal.QueryInterface(d3, ref iid, out dxgi)); try { Check(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out insp)); } finally { Marshal.Release(dxgi); } } finally { Marshal.Release(d3); }
            dev = (IDirect3DDevice)Marshal.GetObjectForIUnknown(insp); Marshal.Release(insp);
            var ii = (IItemInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem)); var gi = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760"); IntPtr ip = ii.CreateForWindow(hwnd, ref gi); item = (GraphicsCaptureItem)Marshal.GetObjectForIUnknown(ip); Marshal.Release(ip);
            Width = item.Size.Width & ~1; Height = item.Size.Height & ~1; if (Width < 64 || Height < 64) throw new InvalidOperationException("The window is minimized.");
            var sz = item.Size; sz.Width = Width; sz.Height = Height; pool = Direct3D11CaptureFramePool.CreateFreeThreaded(dev, DirectXPixelFormat.B8G8R8A8UIntNormalized, Buffers, sz);
            pool.FrameArrived += (p, e) => Take(); item.Closed += (s, e) => stop = true; session = pool.CreateCaptureSession(item);
            try { session.IsCursorCaptureEnabled = false; } catch { }   // Windows 10 2004 and later
            try { if (WantSound) { OpenSound(); Sound = true; } } catch { ac = null; cap = null; Sound = false; }   // before Windows 10 2004, or no sound device: a silent video
            session.StartCapture(); for (int i = 0; i < 200 && last == null && !stop; i++) Thread.Sleep(10); if (last == null) throw new InvalidOperationException("No picture came from the window.");
        }
        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

        // the sound of the window's own program (and what it started), nothing else
        void OpenSound()
        {
            uint pid; GetWindowThreadProcessId(hwnd, out pid); IntPtr a = Marshal.AllocHGlobal(12), pv = Marshal.AllocHGlobal(24); try
            {
                Marshal.WriteInt32(a, 0, 1); Marshal.WriteInt32(a, 4, (int)pid); Marshal.WriteInt32(a, 8, 0);   // process loopback, this program and its children
                for (int i = 0; i < 24; i++) Marshal.WriteByte(pv, i, 0); Marshal.WriteInt16(pv, 0, 65); Marshal.WriteInt32(pv, 8, 12); Marshal.WriteIntPtr(pv, 16, a);   // VT_BLOB
                var iid = typeof(IAudioClient).GUID; var done = new ActDone(); IActOp op; Check(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, pv, done, out op)); if (!done.Ev.WaitOne(3000)) throw new TimeoutException();
                int hr; object o; op.GetActivateResult(out hr, out o); Check(hr); ac = (IAudioClient)o; GC.KeepAlive(done);
            }
            finally { Marshal.FreeHGlobal(pv); Marshal.FreeHGlobal(a); }
            var f = new WaveFormat { Tag = 1, Ch = 2, Rate = Rate, Bytes = Rate * 4, Align = 4, Bits = 16 }; Check(ac.Initialize(0, 0x00020000 | 0x80000000, 2000000, 0, ref f, IntPtr.Zero));
            var ci = typeof(IAudioCapture).GUID; object c; Check(ac.GetService(ref ci, out c)); cap = (IAudioCapture)c;
        }

        // ------------------------------------------------------------ pictures: the newest one is kept until the encoder is done with it
        void Take() { Direct3D11CaptureFrame f = null; try { f = pool.TryGetNextFrame(); } catch { } if (f == null) return; Shot old; lock (gate) { old = last; last = new Shot { F = f }; Fresh++; } Drop(old); }
        void Drop(Shot s) { if (s == null) return; bool end; lock (gate) end = --s.Refs == 0; if (end) try { s.F.Dispose(); } catch { } }

        // ------------------------------------------------------------ sound: what came in; quiet stretches are filled up so it stays in step with the picture
        void Listen()
        {
            if (cap == null) return; uint n;
            while (cap.GetNextPacketSize(out n) >= 0 && n > 0)
            {
                IntPtr d; uint fr, fl; ulong a, b; if (cap.GetBuffer(out d, out fr, out fl, out a, out b) < 0) break; var x = new byte[fr * 4]; Packets++; if ((fl & 2) == 0) { Marshal.Copy(d, x, 0, x.Length); for (int i = 0; i + 1 < x.Length; i += 32) Loudest = Math.Max(Loudest, Math.Abs((int)BitConverter.ToInt16(x, i))); } cap.ReleaseBuffer(fr); Put(x);
            }
            long due = (long)(clock.Elapsed.TotalSeconds * Rate), have = soundAt + (pcm.Length - pcmRead) / 4; if (due - have > Rate / 4) Put(new byte[(due - have - Rate / 20) * 4]);
        }
        void Put(byte[] x) { if (pcmRead > 4000000) { var rest = new byte[pcm.Length - pcmRead]; pcm.Position = pcmRead; pcm.Read(rest, 0, rest.Length); pcm.SetLength(0); pcm.Write(rest, 0, rest.Length); pcmRead = 0; } pcm.Position = pcm.Length; pcm.Write(x, 0, x.Length); }

        // one thread answers the encoder: a picture when its time has come, sound when 20 ms are there
        void Pump()
        {
            timeBeginPeriod(1); try
            {
                while (true)
                {
                    if (!IsWindow(hwnd)) stop = true; Listen(); Want[] l; lock (gate) { l = wants.ToArray(); if (stop) wants.Clear(); }
                    foreach (var w in l)
                    {
                        if (stop) { w.R.Sample = null; w.D.Complete(); continue; }
                        if (w.Video)
                        {
                            double at = videoAt / (double)fps; if (clock.Elapsed.TotalSeconds < at) continue; Shot s; lock (gate) { s = last; s.Refs++; }
                            // behind by more than two pictures (a busy PC): the ones that are late are left out, not sent in a rush
                            long now = (long)(clock.Elapsed.TotalSeconds * fps); if (now - videoAt > 2) videoAt = now; var m = MediaStreamSample.CreateFromDirect3D11Surface(s.F.Surface, TimeSpan.FromSeconds(videoAt / (double)fps)); m.Duration = TimeSpan.FromSeconds(1.0 / fps); m.Processed += (q, e) => Drop(s); w.R.Sample = m; videoAt++;
                        }
                        else
                        {
                            if (pcm.Length - pcmRead < Chunk * 4) continue; var x = new byte[Chunk * 4]; pcm.Position = pcmRead; pcm.Read(x, 0, x.Length); pcmRead += x.Length; var m = MediaStreamSample.CreateFromBuffer(x.AsBuffer(), TimeSpan.FromSeconds(soundAt / (double)Rate)); m.Duration = TimeSpan.FromSeconds(Chunk / (double)Rate); w.R.Sample = m; soundAt += Chunk;
                        }
                        lock (gate) wants.Remove(w); w.D.Complete();
                    }
                    if (stop && !Running) return; if (stop && (main == null || !main.IsAlive || !clock.IsRunning)) return; Thread.Sleep(2);
                }
            }
            catch (Exception ex) { if (Error == null) Error = ex.Message; stop = true; Want[] l; lock (gate) { l = wants.ToArray(); wants.Clear(); } foreach (var w in l) try { w.R.Sample = null; w.D.Complete(); } catch { } }
            finally { timeEndPeriod(1); }
        }
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

        void Close()
        {
            try { if (ac != null) ac.Stop(); } catch { } cap = null; ac = null; try { if (session != null) session.Dispose(); } catch { } try { if (pool != null) pool.Dispose(); } catch { }
            Shot s; lock (gate) { s = last; last = null; } Drop(s); try { var x = dev as IDisposable; if (x != null) x.Dispose(); } catch { }
        }
    }
}
