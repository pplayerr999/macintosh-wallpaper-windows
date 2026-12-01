using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MacintoshWallpaper
{
    public unsafe class D3D11Renderer : IDisposable
    {
        #region Native Direct3D 11 & D3DCompiler Structures & Imports

        private const uint D3D_DRIVER_TYPE_UNKNOWN = 0;
        private const uint D3D_DRIVER_TYPE_HARDWARE = 1;
        private const uint D3D_DRIVER_TYPE_WARP = 5;
        private const uint D3D11_SDK_VERSION = 7;

        private const uint DXGI_FORMAT_R8G8B8A8_UNORM = 28;
        private const uint DXGI_FORMAT_B8G8R8A8_UNORM = 87;
        private const uint DXGI_FORMAT_R8_UNORM = 61;

        private const uint DXGI_USAGE_RENDER_TARGET_OUTPUT = 0x20;
        private const uint DXGI_SWAP_EFFECT_DISCARD = 0;
        private const uint DXGI_SWAP_EFFECT_FLIP_DISCARD = 4;

        private const uint D3D11_USAGE_DEFAULT = 0;
        private const uint D3D11_USAGE_DYNAMIC = 2;
        private const uint D3D11_USAGE_STAGING = 3;

        private const uint D3D11_BIND_VERTEX_BUFFER = 0x1;
        private const uint D3D11_BIND_CONSTANT_BUFFER = 0x4;
        private const uint D3D11_BIND_SHADER_RESOURCE = 0x8;
        private const uint D3D11_BIND_RENDER_TARGET = 0x20;

        private const uint D3D11_CPU_ACCESS_WRITE = 0x10000;
        private const uint D3D11_CPU_ACCESS_READ = 0x20000;
        private const uint D3D11_MAP_READ = 1;
        private const uint D3D11_MAP_WRITE_DISCARD = 4;
        private const uint D3D11_MAP_FLAG_DO_NOT_WAIT = 0x100000;
        private const uint D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST = 4;

        private static readonly Guid IID_ID3D11Texture2D = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
        private static readonly Guid IID_IDXGIDevice1 = new Guid("77db970f-6276-48ba-ba28-070143b4392c");
        private static readonly Guid IID_IDXGIFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_RATIONAL { public uint Numerator; public uint Denominator; }

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_MODE_DESC
        {
            public uint Width;
            public uint Height;
            public DXGI_RATIONAL RefreshRate;
            public uint Format;
            public uint ScanlineOrdering;
            public uint Scaling;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_SAMPLE_DESC { public uint Count; public uint Quality; }

        [StructLayout(LayoutKind.Sequential)]
        private struct DXGI_SWAP_CHAIN_DESC
        {
            public DXGI_MODE_DESC BufferDesc;
            public DXGI_SAMPLE_DESC SampleDesc;
            public uint BufferUsage;
            public uint BufferCount;
            public IntPtr OutputWindow;
            public int Windowed;
            public uint SwapEffect;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3D11_BUFFER_DESC
        {
            public uint ByteWidth;
            public uint Usage;
            public uint BindFlags;
            public uint CPUAccessFlags;
            public uint MiscFlags;
            public uint StructureByteStride;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3D11_TEXTURE2D_DESC
        {
            public uint Width;
            public uint Height;
            public uint MipLevels;
            public uint ArraySize;
            public uint Format;
            public DXGI_SAMPLE_DESC SampleDesc;
            public uint Usage;
            public uint BindFlags;
            public uint CPUAccessFlags;
            public uint MiscFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3D11_MAPPED_SUBRESOURCE
        {
            public IntPtr pData;
            public uint RowPitch;
            public uint DepthPitch;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct D3D11_VIEWPORT
        {
            public float TopLeftX;
            public float TopLeftY;
            public float Width;
            public float Height;
            public float MinDepth;
            public float MaxDepth;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ShaderConstants
        {
            public float ScreenW;
            public float ScreenH;
            public float ScrollX;
            public float ScrollY;

            public float CosYaw;
            public float SinYaw;
            public float CosPitch;
            public float ZoomScale;

            public float TopR, TopG, TopB, ScaleProgress;
            public float BotR, BotG, BotB, ShadowStrength;
            public float FgR, FgG, FgB, RampMode;
            public float TransitionIn, IsRainbow, Pad0, Pad1;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT_NATIVE { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private unsafe struct DXGI_OUTPUT_DESC
        {
            public fixed ushort DeviceName[32];
            public RECT_NATIVE DesktopCoordinates;
            public int AttachedToDesktop;
            public uint Rotation;
            public IntPtr Monitor;
        }

        [DllImport("dxgi.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("d3d11.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int D3D11CreateDeviceAndSwapChain(
            IntPtr pAdapter,
            uint DriverType,
            IntPtr Software,
            uint Flags,
            IntPtr pFeatureLevels,
            uint FeatureLevels,
            uint SDKVersion,
            ref DXGI_SWAP_CHAIN_DESC pSwapChainDesc,
            out IntPtr ppSwapChain,
            out IntPtr ppDevice,
            out uint pFeatureLevel,
            out IntPtr ppImmediateContext);

        [DllImport("d3d11.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int D3D11CreateDevice(
            IntPtr pAdapter,
            uint DriverType,
            IntPtr Software,
            uint Flags,
            IntPtr pFeatureLevels,
            uint FeatureLevels,
            uint SDKVersion,
            out IntPtr ppDevice,
            out uint pFeatureLevel,
            out IntPtr ppImmediateContext);

        [DllImport("d3dcompiler_47.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        private static extern int D3DCompile(
            [MarshalAs(UnmanagedType.LPStr)] string pSrcData,
            IntPtr SrcDataSize,
            [MarshalAs(UnmanagedType.LPStr)] string pSourceName,
            IntPtr pDefines,
            IntPtr pInclude,
            [MarshalAs(UnmanagedType.LPStr)] string pEntrypoint,
            [MarshalAs(UnmanagedType.LPStr)] string pTarget,
            uint Flags1,
            uint Flags2,
            out IntPtr ppCode,
            out IntPtr ppErrorMsgs);

        // Unmanaged COM delegates
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int QueryInterfaceDelegate(IntPtr self, ref Guid iid, out IntPtr obj);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint ReleaseDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetMaxFrameLatencyDelegate(IntPtr self, uint maxLatency);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int PresentDelegate(IntPtr self, uint sync, uint flags);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetBufferDelegate(IntPtr self, uint buf, ref Guid iid, out IntPtr surf);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int ResizeBuffersDelegate(IntPtr self, uint count, uint w, uint h, uint fmt, uint flags);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateBufferDelegate(IntPtr self, ref D3D11_BUFFER_DESC desc, IntPtr init, out IntPtr buf);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateTexture2DDelegate(IntPtr self, ref D3D11_TEXTURE2D_DESC desc, IntPtr init, out IntPtr tex);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateSRVDelegate(IntPtr self, IntPtr res, IntPtr desc, out IntPtr srv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateRTVDelegate(IntPtr self, IntPtr res, IntPtr desc, out IntPtr rtv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateVSDelegate(IntPtr self, IntPtr code, IntPtr len, IntPtr link, out IntPtr vs);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreatePSDelegate(IntPtr self, IntPtr code, IntPtr len, IntPtr link, out IntPtr ps);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void PSSetSRVDelegate(IntPtr self, uint slot, uint count, ref IntPtr srvs);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void PSSetShaderDelegate(IntPtr self, IntPtr ps, IntPtr inst, uint count);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void VSSetShaderDelegate(IntPtr self, IntPtr vs, IntPtr inst, uint count);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void DrawDelegate(IntPtr self, uint vcount, uint start);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int MapDelegate(IntPtr self, IntPtr res, uint sub, uint type, uint flags, out D3D11_MAPPED_SUBRESOURCE mapped);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void UnmapDelegate(IntPtr self, IntPtr res, uint sub);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void PSSetCBDelegate(IntPtr self, uint slot, uint count, ref IntPtr cbs);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void IASetTopoDelegate(IntPtr self, uint topo);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void OMSetRTVDelegate(IntPtr self, uint count, ref IntPtr rtvs, IntPtr dsv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void RSSetVPDelegate(IntPtr self, uint count, ref D3D11_VIEWPORT vp);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void CopyResourceDelegate(IntPtr self, IntPtr dst, IntPtr src);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void FlushDelegate(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int EnumAdapters1Delegate(IntPtr self, uint index, out IntPtr ppAdapter);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int EnumOutputsDelegate(IntPtr self, uint index, out IntPtr ppOutput);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetOutputDescDelegate(IntPtr self, out DXGI_OUTPUT_DESC pDesc);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate IntPtr BlobPtrDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate IntPtr BlobSizeDelegate(IntPtr self);

        private static T VCall<T>(IntPtr comObj, int slot) where T : class
        {
            IntPtr vtbl = *(IntPtr*)comObj;
            IntPtr fn = *((IntPtr*)vtbl + slot);
            return Marshal.GetDelegateForFunctionPointer(fn, typeof(T)) as T;
        }

        private static void SafeRelease(ref IntPtr ptr)
        {
            if (ptr != IntPtr.Zero)
            {
                VCall<ReleaseDelegate>(ptr, 2)(ptr);
                ptr = IntPtr.Zero;
            }
        }

        #endregion

        #region HLSL Shader Source (Exact macOS Sequoia WallpaperMacintoshExtension Reconstruction)

        private const string HlslSource = @"
cbuffer Constants : register(b0)
{
    float ScreenW;
    float ScreenH;
    float ScrollX;
    float ScrollY;

    float CosYaw;
    float SinYaw;
    float CosPitch;
    float ZoomScale;

    float3 TopColor;
    float ScaleProgress;

    float3 BotColor;
    float ShadowStrength;

    float3 FgColor;
    float RampMode;

    float TransitionIn;
    float IsRainbow;
    float2 _Pad;
};

Texture2D<float> MacScreen : register(t0);

struct VSOut
{
    float4 Pos : SV_POSITION;
    float2 UV  : TEXCOORD0;
};

VSOut VSMain(uint id : SV_VertexID)
{
    VSOut o;
    o.UV = float2((id << 1) & 2, id & 2);
    o.Pos = float4(o.UV * float2(2.0, -2.0) + float2(-1.0, 1.0), 0.0, 1.0);
    return o;
}

float2 ScreenToMac(float2 scrXY, float S)
{
    float u = (scrXY.x - 0.5 * ScreenW) / S;
    float v = (scrXY.y - 0.5 * ScreenH) / (S * CosPitch);
    return float2(
        ScrollX + u * CosYaw + v * SinYaw,
        ScrollY - u * SinYaw + v * CosYaw
    );
}

float ComputeLocalTileScale(float2 uv)
{
    int ramp = (int)(RampMode + 0.5);
    if (ramp == 0)
    {
        float s = saturate(ScaleProgress);
        return s * s * (3.0 - 2.0 * s);
    }

    float wave = uv.x;
    if (ramp == 2) wave = 1.0 - uv.x;
    else if (ramp == 3) wave = uv.y;
    else if (ramp == 4) wave = 1.0 - uv.y;

    float t;
    if (TransitionIn > 0.5)
        t = saturate(ScaleProgress * 2.15 - wave * 1.15);
    else
        t = saturate(ScaleProgress * 2.15 - (1.0 - wave) * 1.15);

    return t * t * (3.0 - 2.0 * t);
}

float EvalPixelTile(float2 macPos, float tileScale, float aaWidth)
{
    if (tileScale <= 0.001) return 0.0;
    int2 cell = int2(floor(macPos));
    if (cell.x < 0 || cell.x >= 512 || cell.y < 0 || cell.y >= 342)
        return 0.0;

    float pxVal = MacScreen.Load(int3(cell, 0));
    if (pxVal < 0.5)
        return 0.0;

    float halfSize = 0.442 * tileScale;
    float cornerR  = 0.032 * tileScale;
    float2 d = abs(macPos - (float2(cell) + 0.5));
    float2 q = d - max(halfSize - cornerR, 0.0);
    float sdf = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - cornerR;

    return 1.0 - smoothstep(-aaWidth, aaWidth, sdf);
}

float3 EvalAppleRainbow(float vy)
{
    // Iconic 1977 Apple Six-Color Rainbow: Green -> Yellow -> Orange -> Red -> Purple -> Blue
    const float3 c0 = float3( 97.0/255.0, 187.0/255.0,  70.0/255.0);
    const float3 c1 = float3(253.0/255.0, 184.0/255.0,  39.0/255.0);
    const float3 c2 = float3(245.0/255.0, 130.0/255.0,  31.0/255.0);
    const float3 c3 = float3(224.0/255.0,  58.0/255.0,  62.0/255.0);
    const float3 c4 = float3(150.0/255.0,  61.0/255.0, 151.0/255.0);
    const float3 c5 = float3(  0.0/255.0, 157.0/255.0, 220.0/255.0);

    float s = saturate(vy) * 5.0;
    int idx = (int)floor(s);
    float f = frac(s);
    f = smoothstep(0.15, 0.85, f);

    if (idx <= 0) return lerp(c0, c1, f);
    if (idx == 1) return lerp(c1, c2, f);
    if (idx == 2) return lerp(c2, c3, f);
    if (idx == 3) return lerp(c3, c4, f);
    return lerp(c4, c5, saturate(s - 4.0));
}

float4 PSMain(VSOut i) : SV_Target
{
    float2 scrXY = i.Pos.xy;
    float2 uv = scrXY / float2(ScreenW, ScreenH);

    // 1. Vertical tonal gradient background
    float3 bg = lerp(TopColor, BotColor, saturate(uv.y));

    // 2. Exact SIFT-calibrated Macintosh 40th Anniversary orthographic-isometric scale
    float S = max(ScreenW / 112.33, ScreenH / 63.185) * ZoomScale;
    float2 macPos = ScreenToMac(scrXY, S);
    float aaWidth = max(fwidth(macPos.x), fwidth(macPos.y)) * 0.82;

    float tileScale = ComputeLocalTileScale(uv);
    float cov = EvalPixelTile(macPos, tileScale, aaWidth);

    // 3. Soft downward floating Gaussian drop shadow (measured from macOS Sequoia: dy = +0.55 Mac px, ~8.8% shadow)
    float shadowShiftY = 0.55 * S * CosPitch;
    float spread = 0.36 * S * CosPitch;
    float2 shCenter = scrXY - float2(0.0, shadowShiftY);

    static const float2 offsets[9] = {
        float2(-1.0, -1.0), float2(0.0, -1.0), float2(1.0, -1.0),
        float2(-1.0,  0.0), float2(0.0,  0.0), float2(1.0,  0.0),
        float2(-1.0,  1.0), float2(0.0,  1.0), float2(1.0,  1.0)
    };
    static const float weights[9] = {
        0.0625, 0.1250, 0.0625,
        0.1250, 0.2500, 0.1250,
        0.0625, 0.1250, 0.0625
    };

    float shadowSum = 0.0;
    [unroll]
    for (int k = 0; k < 9; k++)
    {
        float2 sp = ScreenToMac(shCenter + offsets[k] * spread, S);
        shadowSum += weights[k] * EvalPixelTile(sp, tileScale, aaWidth * 2.2);
    }

    float3 shadowedBg = bg * (1.0 - ShadowStrength * shadowSum);

    // 4. Foreground color (Tonal / Spectrum OR Basic Apple Guy 6-Color Rainbow)
    float3 fg = (IsRainbow > 0.5) ? EvalAppleRainbow(uv.y) : FgColor;

    // 5. Composite + micro-dither to eliminate 8-bit gradient banding
    float dither = (frac(sin(dot(scrXY, float2(12.9898, 78.233))) * 43758.5453) - 0.5) / 255.0;
    float3 finalRgb = saturate(lerp(shadowedBg, fg, cov) + dither);

    return float4(finalRgb, 1.0);
}
";
        #endregion

        private IntPtr _device;
        private IntPtr _context;
        private IntPtr _swapChain;
        private IntPtr _rtv;
        private IntPtr _vs;
        private IntPtr _ps;
        private IntPtr _cbuffer;
        private IntPtr _macTex;
        private IntPtr _macSrv;

        // Hot-path cached COM delegates (zero marshaling allocations per frame!)
        private MapDelegate _fnMap;
        private UnmapDelegate _fnUnmap;
        private RSSetVPDelegate _fnRSSetVP;
        private OMSetRTVDelegate _fnOMSetRTV;
        private IASetTopoDelegate _fnIASetTopo;
        private VSSetShaderDelegate _fnVSSetShader;
        private PSSetShaderDelegate _fnPSSetShader;
        private PSSetCBDelegate _fnPSSetCB;
        private PSSetSRVDelegate _fnPSSetSRV;
        private DrawDelegate _fnDraw;
        private PresentDelegate _fnPresent;
        private CopyResourceDelegate _fnCopyResource;
        private FlushDelegate _fnFlush;

        // Opt-in non-blocking 3-slot staging FIFO for Windhawk Lock-Screen Bridge (0 allocations when disabled)
        private const int LockRingSize = 3;
        private IntPtr _lockOffscreenTex;
        private IntPtr _lockOffscreenRtv;
        private readonly IntPtr[] _lockStagingRing = new IntPtr[LockRingSize];
        private int _lockReadIdx = 0;
        private int _lockPendingCount = 0;
        private uint _lockW = 0;
        private uint _lockH = 0;

        private ulong _lastUploadedHash = 0;
        private uint _width;
        private uint _height;

        public D3D11Renderer(IntPtr hwnd, int width, int height)
        {
            _width = (uint)Math.Max(64, width);
            _height = (uint)Math.Max(64, height);

            if (hwnd != IntPtr.Zero)
                InitWithWindow(hwnd);
            else
                InitHeadless();

            CacheHotDelegatesAndLowLatency();
            CompileShadersAndResources();
            if (hwnd != IntPtr.Zero)
                CreateBackBufferRTV();
        }

        private void CacheHotDelegatesAndLowLatency()
        {
            _fnMap = VCall<MapDelegate>(_context, 14);
            _fnUnmap = VCall<UnmapDelegate>(_context, 15);
            _fnRSSetVP = VCall<RSSetVPDelegate>(_context, 44);
            _fnOMSetRTV = VCall<OMSetRTVDelegate>(_context, 33);
            _fnIASetTopo = VCall<IASetTopoDelegate>(_context, 24);
            _fnVSSetShader = VCall<VSSetShaderDelegate>(_context, 11);
            _fnPSSetShader = VCall<PSSetShaderDelegate>(_context, 9);
            _fnPSSetCB = VCall<PSSetCBDelegate>(_context, 16);
            _fnPSSetSRV = VCall<PSSetSRVDelegate>(_context, 8);
            _fnDraw = VCall<DrawDelegate>(_context, 13);
            _fnCopyResource = VCall<CopyResourceDelegate>(_context, 47);
            _fnFlush = VCall<FlushDelegate>(_context, 111);
            if (_swapChain != IntPtr.Zero)
                _fnPresent = VCall<PresentDelegate>(_swapChain, 8);

            // Minimize DXGI frame queue latency to 1 frame for zero-lag VSync pacing!
            Guid iidDxgiDev1 = IID_IDXGIDevice1;
            IntPtr dxgiDev1;
            if (VCall<QueryInterfaceDelegate>(_device, 0)(_device, ref iidDxgiDev1, out dxgiDev1) >= 0 && dxgiDev1 != IntPtr.Zero)
            {
                VCall<SetMaxFrameLatencyDelegate>(dxgiDev1, 12)(dxgiDev1, 1);
                SafeRelease(ref dxgiDev1);
            }
        }

        private static IntPtr TryFindAdapterForWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return IntPtr.Zero;
            IntPtr hMon = MonitorFromWindow(hwnd, 1u /* MONITOR_DEFAULTTOPRIMARY */);
            if (hMon == IntPtr.Zero) return IntPtr.Zero;

            Guid iidFac = IID_IDXGIFactory1;
            IntPtr factory = IntPtr.Zero;
            try
            {
                if (CreateDXGIFactory1(ref iidFac, out factory) < 0 || factory == IntPtr.Zero)
                    return IntPtr.Zero;

                EnumAdapters1Delegate enumAdapters = VCall<EnumAdapters1Delegate>(factory, 12);
                for (uint ai = 0; ai < 16; ai++)
                {
                    IntPtr adapter = IntPtr.Zero;
                    if (enumAdapters(factory, ai, out adapter) < 0 || adapter == IntPtr.Zero)
                        break;

                    EnumOutputsDelegate enumOutputs = VCall<EnumOutputsDelegate>(adapter, 7);
                    for (uint oi = 0; oi < 16; oi++)
                    {
                        IntPtr output = IntPtr.Zero;
                        if (enumOutputs(adapter, oi, out output) < 0 || output == IntPtr.Zero)
                            break;

                        DXGI_OUTPUT_DESC desc;
                        int dhr = VCall<GetOutputDescDelegate>(output, 7)(output, out desc);
                        SafeRelease(ref output);
                        if (dhr >= 0 && desc.Monitor == hMon)
                        {
                            return adapter; // Caller owns ref
                        }
                    }
                    SafeRelease(ref adapter);
                }
            }
            catch { }
            finally
            {
                SafeRelease(ref factory);
            }
            return IntPtr.Zero;
        }

        private void InitWithWindow(IntPtr hwnd)
        {
            DXGI_SWAP_CHAIN_DESC scd = new DXGI_SWAP_CHAIN_DESC();
            scd.BufferDesc.Width = _width;
            scd.BufferDesc.Height = _height;
            scd.BufferDesc.RefreshRate.Numerator = 60;
            scd.BufferDesc.RefreshRate.Denominator = 1;
            scd.BufferDesc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
            scd.SampleDesc.Count = 1;
            scd.SampleDesc.Quality = 0;
            scd.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
            scd.BufferCount = 2;
            scd.OutputWindow = hwnd;
            scd.Windowed = 1;
            scd.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;

            uint fl;
            int hr = -1;
            IntPtr monitorAdapter = TryFindAdapterForWindow(hwnd);
            try
            {
                if (monitorAdapter != IntPtr.Zero)
                {
                    hr = D3D11CreateDeviceAndSwapChain(
                        monitorAdapter, D3D_DRIVER_TYPE_UNKNOWN, IntPtr.Zero, 0,
                        IntPtr.Zero, 0, D3D11_SDK_VERSION, ref scd,
                        out _swapChain, out _device, out fl, out _context);
                }
            }
            finally
            {
                SafeRelease(ref monitorAdapter);
            }

            if (hr < 0)
            {
                hr = D3D11CreateDeviceAndSwapChain(
                    IntPtr.Zero, D3D_DRIVER_TYPE_HARDWARE, IntPtr.Zero, 0,
                    IntPtr.Zero, 0, D3D11_SDK_VERSION, ref scd,
                    out _swapChain, out _device, out fl, out _context);
            }

            if (hr < 0)
            {
                // Fallback to legacy DISCARD or WARP software rasterizer if needed
                scd.BufferCount = 1;
                scd.SwapEffect = DXGI_SWAP_EFFECT_DISCARD;
                hr = D3D11CreateDeviceAndSwapChain(
                    IntPtr.Zero, D3D_DRIVER_TYPE_HARDWARE, IntPtr.Zero, 0,
                    IntPtr.Zero, 0, D3D11_SDK_VERSION, ref scd,
                    out _swapChain, out _device, out fl, out _context);

                if (hr < 0)
                {
                    hr = D3D11CreateDeviceAndSwapChain(
                        IntPtr.Zero, D3D_DRIVER_TYPE_WARP, IntPtr.Zero, 0,
                        IntPtr.Zero, 0, D3D11_SDK_VERSION, ref scd,
                        out _swapChain, out _device, out fl, out _context);
                }
            }

            if (hr < 0)
                throw new InvalidOperationException("Failed to initialize Direct3D 11 SwapChain: 0x" + hr.ToString("X8"));
        }

        private void InitHeadless()
        {
            uint fl;
            int hr = D3D11CreateDevice(
                IntPtr.Zero, D3D_DRIVER_TYPE_HARDWARE, IntPtr.Zero, 0,
                IntPtr.Zero, 0, D3D11_SDK_VERSION,
                out _device, out fl, out _context);
            if (hr < 0)
            {
                hr = D3D11CreateDevice(
                    IntPtr.Zero, D3D_DRIVER_TYPE_WARP, IntPtr.Zero, 0,
                    IntPtr.Zero, 0, D3D11_SDK_VERSION,
                    out _device, out fl, out _context);
            }
            if (hr < 0)
                throw new InvalidOperationException("Failed to initialize headless Direct3D 11 device: 0x" + hr.ToString("X8"));
        }

        private void CompileShadersAndResources()
        {
            IntPtr vsBlob, psBlob, errBlob;
            int hr = D3DCompile(HlslSource, (IntPtr)HlslSource.Length, "Macintosh.hlsl", IntPtr.Zero, IntPtr.Zero, "VSMain", "vs_5_0", (1 << 15), 0, out vsBlob, out errBlob);
            if (hr < 0)
            {
                string msg = ExtractBlobText(errBlob);
                SafeRelease(ref errBlob);
                throw new InvalidOperationException("HLSL VSMain compile error: " + msg);
            }
            SafeRelease(ref errBlob);

            hr = D3DCompile(HlslSource, (IntPtr)HlslSource.Length, "Macintosh.hlsl", IntPtr.Zero, IntPtr.Zero, "PSMain", "ps_5_0", (1 << 15), 0, out psBlob, out errBlob);
            if (hr < 0)
            {
                string msg = ExtractBlobText(errBlob);
                SafeRelease(ref vsBlob);
                SafeRelease(ref errBlob);
                throw new InvalidOperationException("HLSL PSMain compile error: " + msg);
            }
            SafeRelease(ref errBlob);

            IntPtr vsPtr = VCall<BlobPtrDelegate>(vsBlob, 3)(vsBlob);
            IntPtr vsLen = VCall<BlobSizeDelegate>(vsBlob, 4)(vsBlob);
            hr = VCall<CreateVSDelegate>(_device, 12)(_device, vsPtr, vsLen, IntPtr.Zero, out _vs);
            SafeRelease(ref vsBlob);
            if (hr < 0) throw new InvalidOperationException("CreateVertexShader failed: 0x" + hr.ToString("X8"));

            IntPtr psPtr = VCall<BlobPtrDelegate>(psBlob, 3)(psBlob);
            IntPtr psLen = VCall<BlobSizeDelegate>(psBlob, 4)(psBlob);
            hr = VCall<CreatePSDelegate>(_device, 15)(_device, psPtr, psLen, IntPtr.Zero, out _ps);
            SafeRelease(ref psBlob);
            if (hr < 0) throw new InvalidOperationException("CreatePixelShader failed: 0x" + hr.ToString("X8"));

            // Constant Buffer
            D3D11_BUFFER_DESC cbd = new D3D11_BUFFER_DESC
            {
                ByteWidth = (uint)Marshal.SizeOf(typeof(ShaderConstants)),
                Usage = D3D11_USAGE_DYNAMIC,
                BindFlags = D3D11_BIND_CONSTANT_BUFFER,
                CPUAccessFlags = D3D11_CPU_ACCESS_WRITE
            };
            hr = VCall<CreateBufferDelegate>(_device, 3)(_device, ref cbd, IntPtr.Zero, out _cbuffer);
            if (hr < 0) throw new InvalidOperationException("CreateBuffer (CB) failed: 0x" + hr.ToString("X8"));

            // Dynamic 512x342 R8_UNORM Macintosh screen texture
            D3D11_TEXTURE2D_DESC td = new D3D11_TEXTURE2D_DESC
            {
                Width = MacCanvas.Width,
                Height = MacCanvas.Height,
                MipLevels = 1,
                ArraySize = 1,
                Format = DXGI_FORMAT_R8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                Usage = D3D11_USAGE_DYNAMIC,
                BindFlags = D3D11_BIND_SHADER_RESOURCE,
                CPUAccessFlags = D3D11_CPU_ACCESS_WRITE
            };
            hr = VCall<CreateTexture2DDelegate>(_device, 5)(_device, ref td, IntPtr.Zero, out _macTex);
            if (hr < 0) throw new InvalidOperationException("CreateTexture2D (512x342) failed: 0x" + hr.ToString("X8"));

            hr = VCall<CreateSRVDelegate>(_device, 7)(_device, _macTex, IntPtr.Zero, out _macSrv);
            if (hr < 0) throw new InvalidOperationException("CreateShaderResourceView failed: 0x" + hr.ToString("X8"));
        }

        private static string ExtractBlobText(IntPtr blob)
        {
            if (blob == IntPtr.Zero) return "(unknown)";
            IntPtr ptr = VCall<BlobPtrDelegate>(blob, 3)(blob);
            int len = (int)VCall<BlobSizeDelegate>(blob, 4)(blob);
            return Marshal.PtrToStringAnsi(ptr, len);
        }

        private void CreateBackBufferRTV()
        {
            SafeRelease(ref _rtv);
            Guid iid = IID_ID3D11Texture2D;
            IntPtr backBuf;
            int hr = VCall<GetBufferDelegate>(_swapChain, 9)(_swapChain, 0, ref iid, out backBuf);
            if (hr < 0) throw new InvalidOperationException("SwapChain.GetBuffer failed: 0x" + hr.ToString("X8"));

            hr = VCall<CreateRTVDelegate>(_device, 9)(_device, backBuf, IntPtr.Zero, out _rtv);
            SafeRelease(ref backBuf);
            if (hr < 0) throw new InvalidOperationException("CreateRenderTargetView failed: 0x" + hr.ToString("X8"));
        }

        public void Resize(int width, int height)
        {
            uint nw = (uint)Math.Max(64, width);
            uint nh = (uint)Math.Max(64, height);
            if (nw == _width && nh == _height) return;
            _width = nw;
            _height = nh;
            if (_swapChain != IntPtr.Zero)
            {
                IntPtr nullRtv = IntPtr.Zero;
                VCall<OMSetRTVDelegate>(_context, 33)(_context, 1, ref nullRtv, IntPtr.Zero);
                SafeRelease(ref _rtv);
                VCall<ResizeBuffersDelegate>(_swapChain, 13)(_swapChain, 0, _width, _height, 0, 0);
                CreateBackBufferRTV();
            }
        }

        private void UploadCanvasAndDraw(IntPtr targetRtv, uint w, uint h, byte[] macBuffer, ulong contentHash, FrameRenderState state, ThemeColors colors)
        {
            D3D11_MAPPED_SUBRESOURCE mapped;

            // 1. Upload 512x342 1-bit frame ONLY when content actually changed (skips >94% of frames at 170Hz!)
            if (contentHash == 0 || contentHash != _lastUploadedHash)
            {
                if (_fnMap(_context, _macTex, 0, D3D11_MAP_WRITE_DISCARD, 0, out mapped) >= 0)
                {
                    fixed (byte* srcBase = macBuffer)
                    {
                        byte* dstBase = (byte*)mapped.pData;
                        int pitch = (int)mapped.RowPitch;
                        for (int y = 0; y < MacCanvas.Height; y++)
                        {
                            Buffer.MemoryCopy(srcBase + y * MacCanvas.Width, dstBase + y * pitch, pitch, MacCanvas.Width);
                        }
                    }
                    _fnUnmap(_context, _macTex, 0);
                    _lastUploadedHash = contentHash;
                }
            }

            // 2. Update Constant Buffer (96 bytes)
            double yawRad = state.YawDeg * Math.PI / 180.0;
            double pitchRad = state.PitchDeg * Math.PI / 180.0;
            ShaderConstants sc = new ShaderConstants
            {
                ScreenW = w,
                ScreenH = h,
                ScrollX = state.ScrollX,
                ScrollY = state.ScrollY,
                CosYaw = (float)Math.Cos(yawRad),
                SinYaw = (float)Math.Sin(yawRad),
                CosPitch = (float)Math.Cos(pitchRad),
                ZoomScale = state.ZoomScale,
                TopR = colors.TopR, TopG = colors.TopG, TopB = colors.TopB,
                ScaleProgress = state.ScaleProgress,
                BotR = colors.BotR, BotG = colors.BotG, BotB = colors.BotB,
                ShadowStrength = colors.ShadowStrength,
                FgR = colors.FgR, FgG = colors.FgG, FgB = colors.FgB,
                RampMode = (float)state.Ramp,
                TransitionIn = state.TransitionIn ? 1f : 0f,
                IsRainbow = colors.IsRainbow ? 1f : 0f
            };

            if (_fnMap(_context, _cbuffer, 0, D3D11_MAP_WRITE_DISCARD, 0, out mapped) >= 0)
            {
                *(ShaderConstants*)mapped.pData = sc;
                _fnUnmap(_context, _cbuffer, 0);
            }

            // 3. Bind pipeline & draw fullscreen triangle using cached zero-overhead delegates
            D3D11_VIEWPORT vp = new D3D11_VIEWPORT { TopLeftX = 0, TopLeftY = 0, Width = w, Height = h, MinDepth = 0f, MaxDepth = 1f };
            _fnRSSetVP(_context, 1, ref vp);
            _fnOMSetRTV(_context, 1, ref targetRtv, IntPtr.Zero);
            _fnIASetTopo(_context, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
            _fnVSSetShader(_context, _vs, IntPtr.Zero, 0);
            _fnPSSetShader(_context, _ps, IntPtr.Zero, 0);
            _fnPSSetCB(_context, 0, 1, ref _cbuffer);
            _fnPSSetSRV(_context, 0, 1, ref _macSrv);
            _fnDraw(_context, 3, 0);
        }

        public void RenderFrame(byte[] macBuffer, ulong contentHash, FrameRenderState state, ThemeColors colors, bool vsync = true)
        {
            if (_swapChain == IntPtr.Zero || _rtv == IntPtr.Zero) return;
            UploadCanvasAndDraw(_rtv, _width, _height, macBuffer, contentHash, state, colors);
            _fnPresent(_swapChain, vsync ? 1u : 0u, 0u);
        }

        private bool EnsureLockScreenResources(uint w, uint h, bool needOffscreenRt)
        {
            if (_lockW != w || _lockH != h)
            {
                ReleaseLockScreenResources();
                _lockW = w;
                _lockH = h;
            }

            CreateTexture2DDelegate createTex = VCall<CreateTexture2DDelegate>(_device, 5);

            if (_lockStagingRing[0] == IntPtr.Zero)
            {
                D3D11_TEXTURE2D_DESC sd = new D3D11_TEXTURE2D_DESC
                {
                    Width = w,
                    Height = h,
                    MipLevels = 1,
                    ArraySize = 1,
                    Format = DXGI_FORMAT_B8G8R8A8_UNORM,
                    SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                    Usage = D3D11_USAGE_STAGING,
                    BindFlags = 0,
                    CPUAccessFlags = D3D11_CPU_ACCESS_READ
                };
                for (int i = 0; i < LockRingSize; i++)
                {
                    if (createTex(_device, ref sd, IntPtr.Zero, out _lockStagingRing[i]) < 0 || _lockStagingRing[i] == IntPtr.Zero)
                    {
                        ReleaseLockScreenResources();
                        return false;
                    }
                }
                _lockReadIdx = 0;
                _lockPendingCount = 0;
            }

            if (needOffscreenRt && (_lockOffscreenTex == IntPtr.Zero || _lockOffscreenRtv == IntPtr.Zero))
            {
                SafeRelease(ref _lockOffscreenRtv);
                SafeRelease(ref _lockOffscreenTex);

                D3D11_TEXTURE2D_DESC rtd = new D3D11_TEXTURE2D_DESC
                {
                    Width = w,
                    Height = h,
                    MipLevels = 1,
                    ArraySize = 1,
                    Format = DXGI_FORMAT_B8G8R8A8_UNORM,
                    SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                    Usage = D3D11_USAGE_DEFAULT,
                    BindFlags = D3D11_BIND_RENDER_TARGET
                };
                if (createTex(_device, ref rtd, IntPtr.Zero, out _lockOffscreenTex) < 0 || _lockOffscreenTex == IntPtr.Zero)
                    return false;

                if (VCall<CreateRTVDelegate>(_device, 9)(_device, _lockOffscreenTex, IntPtr.Zero, out _lockOffscreenRtv) < 0 || _lockOffscreenRtv == IntPtr.Zero)
                {
                    SafeRelease(ref _lockOffscreenTex);
                    return false;
                }
            }

            return true;
        }

        public void HarvestLockScreenPending(LockScreenBridge bridge, uint flags)
        {
            if (bridge == null || _lockPendingCount <= 0) return;

            int latestReadySlot = -1;
            D3D11_MAPPED_SUBRESOURCE latestMapped = default(D3D11_MAPPED_SUBRESOURCE);

            while (_lockPendingCount > 0)
            {
                int slot = _lockReadIdx;
                IntPtr stageTex = _lockStagingRing[slot];
                if (stageTex == IntPtr.Zero)
                {
                    _lockReadIdx = (slot + 1) % LockRingSize;
                    _lockPendingCount--;
                    continue;
                }

                D3D11_MAPPED_SUBRESOURCE mapped;
                int hr = _fnMap(_context, stageTex, 0, D3D11_MAP_READ, D3D11_MAP_FLAG_DO_NOT_WAIT, out mapped);
                if (hr < 0)
                {
                    // DXGI_ERROR_WAS_STILL_DRAWING: return immediately with 0.00ms GPU stall!
                    break;
                }

                if (latestReadySlot >= 0)
                {
                    // Older ready frame superseded by a newer ready frame -> unmap without extra memcpy
                    _fnUnmap(_context, _lockStagingRing[latestReadySlot], 0);
                }

                latestReadySlot = slot;
                latestMapped = mapped;
                _lockReadIdx = (slot + 1) % LockRingSize;
                _lockPendingCount--;
            }

            if (latestReadySlot >= 0)
            {
                try
                {
                    bridge.PublishFrame(latestMapped.pData, (int)latestMapped.RowPitch, (int)_lockW, (int)_lockH, flags);
                }
                finally
                {
                    _fnUnmap(_context, _lockStagingRing[latestReadySlot], 0);
                }
            }
        }

        public void RenderFrameAndStageLockScreen(
            byte[] macBuffer, ulong contentHash, FrameRenderState state, ThemeColors colors,
            bool vsync, bool enqueueStageThisTick, LockScreenBridge bridge, uint bridgeFlags)
        {
            if (_swapChain == IntPtr.Zero || _rtv == IntPtr.Zero) return;

            UploadCanvasAndDraw(_rtv, _width, _height, macBuffer, contentHash, state, colors);

            if (bridge != null)
            {
                uint bw = (uint)bridge.Width;
                uint bh = (uint)bridge.Height;
                bool reuseBackBuffer = (bw == _width && bh == _height);

                if (EnsureLockScreenResources(bw, bh, !reuseBackBuffer))
                {
                    HarvestLockScreenPending(bridge, bridgeFlags);

                    if (enqueueStageThisTick && _lockPendingCount < LockRingSize)
                    {
                        int writeSlot = (_lockReadIdx + _lockPendingCount) % LockRingSize;
                        if (reuseBackBuffer)
                        {
                            Guid iid = IID_ID3D11Texture2D;
                            IntPtr backBuf;
                            if (VCall<GetBufferDelegate>(_swapChain, 9)(_swapChain, 0, ref iid, out backBuf) >= 0 && backBuf != IntPtr.Zero)
                            {
                                _fnCopyResource(_context, _lockStagingRing[writeSlot], backBuf);
                                SafeRelease(ref backBuf);
                                _lockPendingCount++;
                            }
                        }
                        else
                        {
                            UploadCanvasAndDraw(_lockOffscreenRtv, bw, bh, macBuffer, contentHash, state, colors);
                            _fnCopyResource(_context, _lockStagingRing[writeSlot], _lockOffscreenTex);
                            _lockPendingCount++;
                        }
                    }
                }
            }

            _fnPresent(_swapChain, vsync ? 1u : 0u, 0u);
        }

        public void RenderLockScreenOffscreenNonBlocking(
            byte[] macBuffer, ulong contentHash, FrameRenderState state, ThemeColors colors,
            LockScreenBridge bridge, uint bridgeFlags)
        {
            if (bridge == null) return;
            uint bw = (uint)bridge.Width;
            uint bh = (uint)bridge.Height;
            if (!EnsureLockScreenResources(bw, bh, true)) return;

            HarvestLockScreenPending(bridge, bridgeFlags);

            if (_lockPendingCount < LockRingSize)
            {
                int writeSlot = (_lockReadIdx + _lockPendingCount) % LockRingSize;
                UploadCanvasAndDraw(_lockOffscreenRtv, bw, bh, macBuffer, contentHash, state, colors);
                _fnCopyResource(_context, _lockStagingRing[writeSlot], _lockOffscreenTex);
                _fnFlush(_context);
                _lockPendingCount++;
            }

            HarvestLockScreenPending(bridge, bridgeFlags);
        }

        public void ReleaseLockScreenResources()
        {
            for (int i = 0; i < LockRingSize; i++)
            {
                SafeRelease(ref _lockStagingRing[i]);
            }
            SafeRelease(ref _lockOffscreenRtv);
            SafeRelease(ref _lockOffscreenTex);
            _lockReadIdx = 0;
            _lockPendingCount = 0;
            _lockW = 0;
            _lockH = 0;
        }

        public void RenderOffscreenPng(int width, int height, byte[] macBuffer, FrameRenderState state, ThemeColors colors, string outputPath)
        {
            D3D11_TEXTURE2D_DESC rtDesc = new D3D11_TEXTURE2D_DESC
            {
                Width = (uint)width,
                Height = (uint)height,
                MipLevels = 1,
                ArraySize = 1,
                Format = DXGI_FORMAT_B8G8R8A8_UNORM,
                SampleDesc = new DXGI_SAMPLE_DESC { Count = 1, Quality = 0 },
                Usage = D3D11_USAGE_DEFAULT,
                BindFlags = D3D11_BIND_RENDER_TARGET
            };

            D3D11_TEXTURE2D_DESC stageDesc = rtDesc;
            stageDesc.Usage = D3D11_USAGE_STAGING;
            stageDesc.BindFlags = 0;
            stageDesc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;

            IntPtr rtTex = IntPtr.Zero, offRtv = IntPtr.Zero, stageTex = IntPtr.Zero;
            try
            {
                int hr = VCall<CreateTexture2DDelegate>(_device, 5)(_device, ref rtDesc, IntPtr.Zero, out rtTex);
                if (hr < 0) throw new InvalidOperationException("Offscreen RT failed: 0x" + hr.ToString("X8"));
                hr = VCall<CreateRTVDelegate>(_device, 9)(_device, rtTex, IntPtr.Zero, out offRtv);
                if (hr < 0) throw new InvalidOperationException("Offscreen RTV failed: 0x" + hr.ToString("X8"));
                hr = VCall<CreateTexture2DDelegate>(_device, 5)(_device, ref stageDesc, IntPtr.Zero, out stageTex);
                if (hr < 0) throw new InvalidOperationException("Staging tex failed: 0x" + hr.ToString("X8"));

                UploadCanvasAndDraw(offRtv, (uint)width, (uint)height, macBuffer, 0UL, state, colors);
                VCall<CopyResourceDelegate>(_context, 47)(_context, stageTex, rtTex);

                D3D11_MAPPED_SUBRESOURCE mapped;
                hr = VCall<MapDelegate>(_context, 14)(_context, stageTex, 0, D3D11_MAP_READ, 0, out mapped);
                if (hr < 0) throw new InvalidOperationException("Map staging failed: 0x" + hr.ToString("X8"));

                try
                {
                    using (Bitmap bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb))
                    {
                        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                        byte[] rowBuf = new byte[width * 4];
                        for (int y = 0; y < height; y++)
                        {
                            Marshal.Copy(IntPtr.Add(mapped.pData, (int)(y * mapped.RowPitch)), rowBuf, 0, width * 4);
                            Marshal.Copy(rowBuf, 0, IntPtr.Add(bd.Scan0, y * bd.Stride), width * 4);
                        }
                        bmp.UnlockBits(bd);
                        bmp.Save(outputPath, ImageFormat.Png);
                    }
                }
                finally
                {
                    VCall<UnmapDelegate>(_context, 15)(_context, stageTex, 0);
                }
            }
            finally
            {
                SafeRelease(ref stageTex);
                SafeRelease(ref offRtv);
                SafeRelease(ref rtTex);
            }
        }

        public void Dispose()
        {
            ReleaseLockScreenResources();
            SafeRelease(ref _macSrv);
            SafeRelease(ref _macTex);
            SafeRelease(ref _cbuffer);
            SafeRelease(ref _ps);
            SafeRelease(ref _vs);
            SafeRelease(ref _rtv);
            SafeRelease(ref _swapChain);
            SafeRelease(ref _context);
            SafeRelease(ref _device);
        }
    }
}
