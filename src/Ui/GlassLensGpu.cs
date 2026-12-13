using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using MirrorpondHUD.Core;

namespace MirrorpondHUD.Ui;

/// <summary>
/// C8 G1 液态玻璃的 GPU 后端：D3D11 compute 处理边带，结果经 staging 纹理读回 Bgr32。
///
/// 为什么不走 WPF 的 ShaderEffect：卡片是分层窗口，PS 3.0 效果由软件渲染，等于把 CPU 路径
/// 再慢一遍（设计文档 §5.8 明确禁止）。这里自己建 device / context，运行时用
/// d3dcompiler_47 编译 cs_5_0，只做「上传半分辨率模糊图 → dispatch → 读回」，
/// 不创建窗口、不碰 DWM 合成。
///
/// 失败策略：任何一步失败都只返回 false 并给出原因，由调用方退回 CPU 路径；
/// 不因为显卡/驱动不支持就关掉折射。纹理按 (源尺寸, 卡片尺寸) 缓存，卡片尺寸稳定时
/// 每帧只 UpdateSubresource + Dispatch + CopyResource + Map。
/// </summary>
internal sealed class GlassLensGpu : IDisposable
{
    // vtable 下标按 10.0.26100 的 d3d11.h 逐项数过（与本机 d3d11.dll 实测一致）；
    // ID3D11Device 继承 IUnknown，ID3D11DeviceContext 继承 ID3D11DeviceChild（4 个方法）。
    const int SlotCreateTexture2D = 5;                  // ID3D11Device
    const int SlotCreateShaderResourceView = 7;
    const int SlotCreateUnorderedAccessView = 8;
    const int SlotCreateComputeShader = 18;

    const int SlotContextMap = 14;                      // ID3D11DeviceContext
    const int SlotContextUnmap = 15;
    const int SlotContextDispatch = 41;
    const int SlotContextCopyResource = 47;
    const int SlotContextUpdateSubresource = 48;
    const int SlotContextCSSetShaderResources = 67;
    const int SlotContextCSSetUnorderedAccessViews = 68;
    const int SlotContextCSSetShader = 69;
    const int SlotContextCSSetConstantBuffers = 71;

    const uint FormatBgra = 87;                         // DXGI_FORMAT_B8G8R8A8_UNORM
    const uint FormatR32Uint = 42;                      // DXGI_FORMAT_R32_UINT
    const uint UsageDefault = 0;
    const uint UsageStaging = 3;
    const uint BindShaderResource = 0x8;
    const uint BindUnorderedAccess = 0x80;
    const uint CpuAccessRead = 0x20000;
    const uint MapRead = 1;

    /// <summary>每张卡片一套纹理；超过这个数就淘汰最久未用的，防止窗口拖动尺寸时无限增长。</summary>
    const int MaxResourceSets = 6;

    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags,
        IntPtr featureLevels, uint featureLevelCount, uint sdkVersion,
        out IntPtr device, out int featureLevel, out IntPtr context);

    [DllImport("d3dcompiler_47.dll")]
    static extern int D3DCompile(IntPtr source, IntPtr sourceSize, string sourceName, IntPtr defines,
        IntPtr include, string entryPoint, string target, uint flags1, uint flags2,
        out IntPtr code, out IntPtr errors);

    [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory", SetLastError = false)]
    static extern void MoveMemory(IntPtr destination, IntPtr source, IntPtr count);

    delegate int CreateTexture2DFn(IntPtr self, ref Texture2DDesc desc, IntPtr initialData, out IntPtr texture);
    delegate int CreateShaderResourceViewFn(IntPtr self, IntPtr resource, IntPtr desc, out IntPtr view);
    delegate int CreateUnorderedAccessViewFn(IntPtr self, IntPtr resource, IntPtr desc, out IntPtr view);
    delegate int CreateComputeShaderFn(IntPtr self, IntPtr code, IntPtr length, IntPtr linkage, out IntPtr shader);
    delegate int MapFn(IntPtr self, IntPtr resource, uint subresource, uint mapType, uint flags, out MappedSubresource mapped);
    delegate int UnmapFn(IntPtr self, IntPtr resource, uint subresource);
    delegate void DispatchFn(IntPtr self, uint x, uint y, uint z);
    delegate void CopyResourceFn(IntPtr self, IntPtr destination, IntPtr source);
    delegate void UpdateSubresourceFn(IntPtr self, IntPtr resource, uint subresource, IntPtr box,
        IntPtr source, uint rowPitch, uint depthPitch);
    delegate void SetShaderResourcesFn(IntPtr self, uint startSlot, uint count, ref IntPtr views);
    delegate void SetUnorderedAccessViewsFn(IntPtr self, uint startSlot, uint count, ref IntPtr views, IntPtr counts);
    delegate void SetShaderFn(IntPtr self, IntPtr shader, IntPtr classInstances, uint count);
    delegate void SetConstantBuffersFn(IntPtr self, uint startSlot, uint count, ref IntPtr buffers);

    [StructLayout(LayoutKind.Sequential)]
    struct SampleDesc { public uint Count; public uint Quality; }

    [StructLayout(LayoutKind.Sequential)]
    struct Texture2DDesc
    {
        public uint Width, Height, MipLevels, ArraySize;
        public uint Format;
        public SampleDesc Sample;
        public uint Usage, BindFlags, CPUAccessFlags, MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MappedSubresource
    {
        public IntPtr Data;
        public uint RowPitch;
        public uint DepthPitch;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ShaderConstants
    {
        public float SizeW, SizeH;
        public float SourceW, SourceH;
        public float ScaleX, ScaleY;
        public float MarginX, MarginY;
        public float Strength, Band, Radius, Chromatic;
        public float Specular, Rim, InnerShadow, Padding;
    }

    sealed class ResourceSet
    {
        public int SourceW, SourceH, CardW, CardH;
        public IntPtr Source, SourceView;
        public IntPtr Output, OutputView;
        public IntPtr Staging;
        public long LastUse;
    }

    readonly List<ResourceSet> _sets = new();
    IntPtr _device, _context, _shader, _constants;
    CreateTexture2DFn _createTexture;
    CreateShaderResourceViewFn _createSourceView;
    CreateUnorderedAccessViewFn _createOutputView;
    CreateComputeShaderFn _createShader;
    MapFn _map;
    UnmapFn _unmap;
    DispatchFn _dispatch;
    CopyResourceFn _copyResource;
    UpdateSubresourceFn _updateSubresource;
    SetShaderResourcesFn _setShaderResources;
    SetUnorderedAccessViewsFn _setUnorderedAccessViews;
    SetShaderFn _setShader;
    SetConstantBuffersFn _setConstantBuffers;
    long _clock;
    bool _disposed;

    /// <summary>创建共享 device、编译着色器、建常量缓冲。失败时 reason 可直接进日志。</summary>
    public static bool TryCreate(out GlassLensGpu gpu, out string reason)
    {
        gpu = null;
        var instance = new GlassLensGpu();
        if (!instance.Initialize(out reason))
        {
            instance.Dispose();
            return false;
        }
        gpu = instance;
        return true;
    }

    bool Initialize(out string reason)
    {
        int hr = D3D11CreateDevice(IntPtr.Zero, 1 /* HARDWARE */, IntPtr.Zero, 0x20 /* BGRA_SUPPORT */,
            IntPtr.Zero, 0, 7 /* D3D11_SDK_VERSION */, out _device, out _, out _context);
        if (hr < 0 || _device == IntPtr.Zero || _context == IntPtr.Zero)
        {
            reason = $"D3D11CreateDevice 失败（0x{hr:X8}）";
            return false;
        }

        _createTexture = Fn<CreateTexture2DFn>(_device, SlotCreateTexture2D);
        _createSourceView = Fn<CreateShaderResourceViewFn>(_device, SlotCreateShaderResourceView);
        _createOutputView = Fn<CreateUnorderedAccessViewFn>(_device, SlotCreateUnorderedAccessView);
        _createShader = Fn<CreateComputeShaderFn>(_device, SlotCreateComputeShader);
        _map = Fn<MapFn>(_context, SlotContextMap);
        _unmap = Fn<UnmapFn>(_context, SlotContextUnmap);
        _dispatch = Fn<DispatchFn>(_context, SlotContextDispatch);
        _copyResource = Fn<CopyResourceFn>(_context, SlotContextCopyResource);
        _updateSubresource = Fn<UpdateSubresourceFn>(_context, SlotContextUpdateSubresource);
        _setShaderResources = Fn<SetShaderResourcesFn>(_context, SlotContextCSSetShaderResources);
        _setUnorderedAccessViews = Fn<SetUnorderedAccessViewsFn>(_context, SlotContextCSSetUnorderedAccessViews);
        _setShader = Fn<SetShaderFn>(_context, SlotContextCSSetShader);
        _setConstantBuffers = Fn<SetConstantBuffersFn>(_context, SlotContextCSSetConstantBuffers);
        _constants = CreateConstantBuffer(out reason);
        if (_constants == IntPtr.Zero) return false;

        if (!CreateShader(out reason))
        {
            reason = "编译计算着色器失败：" + reason;
            return false;
        }
        return true;
    }

    IntPtr CreateConstantBuffer(out string reason)
    {
        var desc = new BufferDesc
        {
            ByteWidth = 64,
            Usage = UsageDefault,
            BindFlags = 0x4 /* CONSTANT_BUFFER */,
            CPUAccessFlags = 0,
            MiscFlags = 0,
            StructureByteStride = 0,
        };
        int hr = CreateBuffer(desc, IntPtr.Zero, out IntPtr buffer);
        if (hr < 0 || buffer == IntPtr.Zero)
        {
            reason = $"CreateBuffer 失败（0x{hr:X8}）";
            return IntPtr.Zero;
        }
        reason = "";
        return buffer;
    }

    bool CreateShader(out string reason)
    {
        byte[] source = System.Text.Encoding.ASCII.GetBytes(ShaderSource);
        GCHandle pin = GCHandle.Alloc(source, GCHandleType.Pinned);
        IntPtr code = IntPtr.Zero, errors = IntPtr.Zero;
        try
        {
            int hr = D3DCompile(pin.AddrOfPinnedObject(), new IntPtr(source.Length), "GlassLensGpu",
                IntPtr.Zero, IntPtr.Zero, "CSMain", "cs_5_0", 0, 0, out code, out errors);
            if (hr < 0 || code == IntPtr.Zero)
            {
                reason = hr < 0 ? $"0x{hr:X8} {BlobText(errors)}" : "D3DCompile 返回空字节码";
                return false;
            }
            IntPtr pointer = Marshal.ReadIntPtr(Marshal.ReadIntPtr(code), 3 * IntPtr.Size);
            var getPointer = (GetBlobPointerFn)Marshal.GetDelegateForFunctionPointer(pointer, typeof(GetBlobPointerFn));
            IntPtr sizePointer = Marshal.ReadIntPtr(Marshal.ReadIntPtr(code), 4 * IntPtr.Size);
            var getSize = (GetBlobSizeFn)Marshal.GetDelegateForFunctionPointer(sizePointer, typeof(GetBlobSizeFn));
            IntPtr buffer = getPointer(code);
            int size = (int)getSize(code);
            hr = _createShader(_device, buffer, new IntPtr(size), IntPtr.Zero, out _shader);
            if (hr < 0 || _shader == IntPtr.Zero)
            {
                reason = $"CreateComputeShader 失败（0x{hr:X8}）";
                return false;
            }
            reason = "";
            return true;
        }
        finally
        {
            pin.Free();
            if (code != IntPtr.Zero) Marshal.Release(code);
            if (errors != IntPtr.Zero) Marshal.Release(errors);
        }
    }

    public bool Process(byte[] blurred, int sourceW, int sourceH, byte[] destination,
        int cardW, int cardH, int margin, double scaleX, double scaleY, double radiusPx,
        int strengthPx, int bandPx, out string error)
    {
        error = "";
        if (_disposed) { error = "GPU 后端已释放"; return false; }
        if (blurred is null || destination is null) { error = "缓冲区为空"; return false; }
        if (sourceW < 2 || sourceH < 2 || cardW < 2 || cardH < 2) { error = "尺寸非法"; return false; }
        if (blurred.Length < sourceW * sourceH * 4) { error = "源缓冲不足"; return false; }
        if (destination.Length < cardW * cardH * 4) { error = "目标缓冲不足"; return false; }

        ResourceSet set = GetResourceSet(sourceW, sourceH, cardW, cardH, out error);
        if (set is null) return false;

        var constants = new ShaderConstants
        {
            SizeW = cardW,
            SizeH = cardH,
            SourceW = sourceW,
            SourceH = sourceH,
            ScaleX = (float)scaleX,
            ScaleY = (float)scaleY,
            MarginX = margin,
            MarginY = margin,
            Strength = strengthPx,
            Band = bandPx,
            Radius = (float)Math.Max(0, radiusPx),
            Chromatic = (float)(GlassLens.Chromatic / 100.0 * 0.8),
            Specular = (float)(GlassLens.Specular / 100.0),
            Rim = (float)GlassLens.Rim,
            InnerShadow = (float)GlassLens.InnerShadow,
        };
        var sourceHandle = GCHandle.Alloc(blurred, GCHandleType.Pinned);
        GCHandle destinationHandle = default;
        try
        {
            _updateSubresource(_context, set.Source, 0, IntPtr.Zero, sourceHandle.AddrOfPinnedObject(),
                (uint)(sourceW * 4), 0);
            UpdateConstants(constants);

            IntPtr constantBuffer = _constants;
            _setConstantBuffers(_context, 0, 1, ref constantBuffer);
            IntPtr sourceView = set.SourceView;
            _setShaderResources(_context, 0, 1, ref sourceView);
            IntPtr outputView = set.OutputView;
            _setUnorderedAccessViews(_context, 0, 1, ref outputView, IntPtr.Zero);
            _setShader(_context, _shader, IntPtr.Zero, 0);
            _dispatch(_context, (uint)((cardW + 7) / 8), (uint)((cardH + 7) / 8), 1);

            // 解绑后再 CopyResource，避免同一资源同时作为 UAV 与拷贝源（调试层会报错）。
            IntPtr none = IntPtr.Zero;
            _setUnorderedAccessViews(_context, 0, 1, ref none, IntPtr.Zero);
            _setShaderResources(_context, 0, 1, ref none);
            _copyResource(_context, set.Staging, set.Output);

            int hr = _map(_context, set.Staging, 0, MapRead, 0, out MappedSubresource mapped);
            if (hr < 0 || mapped.Data == IntPtr.Zero)
            {
                error = $"Map staging 失败（0x{hr:X8}）";
                return false;
            }
            destinationHandle = GCHandle.Alloc(destination, GCHandleType.Pinned);
            try
            {
                int rowBytes = cardW * 4;
                if (mapped.RowPitch == (uint)rowBytes)
                {
                    MoveMemory(destinationHandle.AddrOfPinnedObject(), mapped.Data, new IntPtr(rowBytes * cardH));
                }
                else
                {
                    for (int y = 0; y < cardH; y++)
                    {
                        IntPtr sourceRow = new(mapped.Data.ToInt64() + (long)y * mapped.RowPitch);
                        IntPtr destinationRow = new(destinationHandle.AddrOfPinnedObject().ToInt64() + (long)y * rowBytes);
                        MoveMemory(destinationRow, sourceRow, new IntPtr(rowBytes));
                    }
                }
            }
            finally
            {
                _unmap(_context, set.Staging, 0);
            }
        }
        catch (Exception ex)
        {
            error = "GPU 处理异常：" + ex.Message;
            return false;
        }
        finally
        {
            if (destinationHandle.IsAllocated) destinationHandle.Free();
            sourceHandle.Free();
        }
        return true;
    }

    void UpdateConstants(ShaderConstants constants)
    {
        int size = Marshal.SizeOf<ShaderConstants>();
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(constants, buffer, false);
            _updateSubresource(_context, _constants, 0, IntPtr.Zero, buffer, (uint)size, 0);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    ResourceSet GetResourceSet(int sourceW, int sourceH, int cardW, int cardH, out string error)
    {
        error = "";
        foreach (ResourceSet existing in _sets)
        {
            if (existing.SourceW == sourceW && existing.SourceH == sourceH &&
                existing.CardW == cardW && existing.CardH == cardH)
            {
                existing.LastUse = ++_clock;
                return existing;
            }
        }

        var set = new ResourceSet
        {
            SourceW = sourceW,
            SourceH = sourceH,
            CardW = cardW,
            CardH = cardH,
            LastUse = ++_clock,
        };
        if (!CreateResources(set, out error))
        {
            ReleaseResources(set);
            return null;
        }
        if (_sets.Count >= MaxResourceSets)
        {
            ResourceSet oldest = _sets[0];
            foreach (ResourceSet item in _sets)
            {
                if (item.LastUse < oldest.LastUse) oldest = item;
            }
            _sets.Remove(oldest);
            ReleaseResources(oldest);
        }
        _sets.Add(set);
        return set;
    }

    bool CreateResources(ResourceSet set, out string error)
    {
        var source = new Texture2DDesc
        {
            Width = (uint)set.SourceW,
            Height = (uint)set.SourceH,
            MipLevels = 1,
            ArraySize = 1,
            Format = FormatBgra,
            Sample = new SampleDesc { Count = 1, Quality = 0 },
            Usage = UsageDefault,
            BindFlags = BindShaderResource,
            CPUAccessFlags = 0,
            MiscFlags = 0,
        };
        int hr = _createTexture(_device, ref source, IntPtr.Zero, out set.Source);
        if (hr < 0 || set.Source == IntPtr.Zero) { error = $"创建源纹理失败（0x{hr:X8}）"; return false; }
        hr = _createSourceView(_device, set.Source, IntPtr.Zero, out set.SourceView);
        if (hr < 0 || set.SourceView == IntPtr.Zero) { error = $"创建源视图失败（0x{hr:X8}）"; return false; }

        var output = new Texture2DDesc
        {
            Width = (uint)set.CardW,
            Height = (uint)set.CardH,
            MipLevels = 1,
            ArraySize = 1,
            Format = FormatR32Uint,
            Sample = new SampleDesc { Count = 1, Quality = 0 },
            Usage = UsageDefault,
            BindFlags = BindUnorderedAccess,
            CPUAccessFlags = 0,
            MiscFlags = 0,
        };
        hr = _createTexture(_device, ref output, IntPtr.Zero, out set.Output);
        if (hr < 0 || set.Output == IntPtr.Zero) { error = $"创建输出纹理失败（0x{hr:X8}）"; return false; }
        hr = _createOutputView(_device, set.Output, IntPtr.Zero, out set.OutputView);
        if (hr < 0 || set.OutputView == IntPtr.Zero) { error = $"创建输出视图失败（0x{hr:X8}）"; return false; }

        var staging = new Texture2DDesc
        {
            Width = (uint)set.CardW,
            Height = (uint)set.CardH,
            MipLevels = 1,
            ArraySize = 1,
            Format = FormatR32Uint,
            Sample = new SampleDesc { Count = 1, Quality = 0 },
            Usage = UsageStaging,
            BindFlags = 0,
            CPUAccessFlags = CpuAccessRead,
            MiscFlags = 0,
        };
        hr = _createTexture(_device, ref staging, IntPtr.Zero, out set.Staging);
        if (hr < 0 || set.Staging == IntPtr.Zero) { error = $"创建回读纹理失败（0x{hr:X8}）"; return false; }
        error = "";
        return true;
    }

    static void ReleaseResources(ResourceSet set)
    {
        if (set.SourceView != IntPtr.Zero) Marshal.Release(set.SourceView);
        if (set.Source != IntPtr.Zero) Marshal.Release(set.Source);
        if (set.OutputView != IntPtr.Zero) Marshal.Release(set.OutputView);
        if (set.Output != IntPtr.Zero) Marshal.Release(set.Output);
        if (set.Staging != IntPtr.Zero) Marshal.Release(set.Staging);
        set.Source = set.SourceView = set.Output = set.OutputView = set.Staging = IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (ResourceSet set in _sets) ReleaseResources(set);
        _sets.Clear();
        if (_shader != IntPtr.Zero) { Marshal.Release(_shader); _shader = IntPtr.Zero; }
        if (_constants != IntPtr.Zero) { Marshal.Release(_constants); _constants = IntPtr.Zero; }
        if (_context != IntPtr.Zero) { Marshal.Release(_context); _context = IntPtr.Zero; }
        if (_device != IntPtr.Zero) { Marshal.Release(_device); _device = IntPtr.Zero; }
    }

    static string BlobText(IntPtr blob)
    {
        if (blob == IntPtr.Zero) return "";
        try
        {
            IntPtr pointerMethod = Marshal.ReadIntPtr(Marshal.ReadIntPtr(blob), 3 * IntPtr.Size);
            var getPointer = (GetBlobPointerFn)Marshal.GetDelegateForFunctionPointer(pointerMethod, typeof(GetBlobPointerFn));
            IntPtr sizeMethod = Marshal.ReadIntPtr(Marshal.ReadIntPtr(blob), 4 * IntPtr.Size);
            var getSize = (GetBlobSizeFn)Marshal.GetDelegateForFunctionPointer(sizeMethod, typeof(GetBlobSizeFn));
            int size = (int)getSize(blob);
            if (size <= 0) return "";
            return Marshal.PtrToStringAnsi(getPointer(blob), Math.Min(size, 2048)) ?? "";
        }
        catch (Exception ex)
        {
            return "读取编译错误信息失败：" + ex.Message;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BufferDesc
    {
        public uint ByteWidth, Usage, BindFlags, CPUAccessFlags, MiscFlags, StructureByteStride;
    }

    delegate int CreateBufferFn(IntPtr self, ref BufferDesc desc, IntPtr initialData, out IntPtr buffer);

    CreateBufferFn _createBufferFn;
    int CreateBuffer(BufferDesc desc, IntPtr initialData, out IntPtr buffer)
    {
        _createBufferFn ??= Fn<CreateBufferFn>(_device, 3);
        return _createBufferFn(_device, ref desc, initialData, out buffer);
    }

    delegate IntPtr GetBlobPointerFn(IntPtr self);
    delegate IntPtr GetBlobSizeFn(IntPtr self);

    static IntPtr Method(IntPtr instance, int slot) =>
        Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size);

    static T Fn<T>(IntPtr instance, int slot) where T : class =>
        (T)(object)Marshal.GetDelegateForFunctionPointer(Method(instance, slot), typeof(T));

    const string ShaderSource = @"
Texture2D<float4> Blurred : register(t0);
RWTexture2D<uint> Output : register(u0);

cbuffer Params : register(b0)
{
    float2 Size;
    float2 SourceSize;
    float2 Scale;
    float2 Margin;
    float Strength;
    float Band;
    float Radius;
    float Chromatic;
    float Specular;
    float Rim;
    float InnerShadow;
    float Padding;
};

float SdfRoundRect(float2 p, float2 size, float radius)
{
    float2 halfSize = size * 0.5;
    float r = min(radius, min(halfSize.x, halfSize.y));
    float2 q = abs(p - halfSize) - (halfSize - r);
    float outside = length(max(q, 0.0));
    float inside = min(max(q.x, q.y), 0.0);
    return outside + inside - r;
}

float2 Gradient(float2 p, float2 size, float radius)
{
    float2 halfSize = size * 0.5;
    float r = min(radius, min(halfSize.x, halfSize.y));
    float2 local = p - halfSize;
    float2 q = abs(local) - (halfSize - r);
    float2 s = float2(local.x < 0 ? -1.0 : 1.0, local.y < 0 ? -1.0 : 1.0);

    if (q.x > 0.0 || q.y > 0.0)
    {
        float2 g = max(q, 0.0) * s;
        float len = length(g);
        return len < 1e-9 ? float2(0, 0) : g / len;
    }
    return q.x > q.y ? float2(s.x, 0) : float2(0, s.y);
}

float SmoothStep(float edge0, float edge1, float x)
{
    if (edge1 <= edge0) return x >= edge1 ? 1.0 : 0.0;
    float t = saturate((x - edge0) / (edge1 - edge0));
    return t * t * (3.0 - 2.0 * t);
}

float SpecularFactor(float2 n, float edge)
{
    float2 v = n * 1.5;
    float len = sqrt(dot(v, v) + 1.0);
    float3 normal = float3(v / len, 1.0 / len);
    float3 lightDir = normalize(float3(-0.45, -0.75, 0.50));
    float dotNL = max(dot(normal, lightDir), 0.0);
    return pow(dotNL, 24.0) * edge;
}

float4 LoadClamped(int2 p, int2 size)
{
    p = clamp(p, int2(0, 0), size - 1);
    return Blurred.Load(int3(p, 0));
}

float4 SampleBilinear(float2 position, int2 size)
{
    float2 p = position - 0.5;
    float2 base = floor(p);
    int2 i0 = (int2)base;
    float2 f = p - base;

    if (i0.x < 0) { i0.x = 0; f.x = 0.0; }
    if (i0.y < 0) { i0.y = 0; f.y = 0.0; }
    int2 i1 = min(i0 + 1, size - 1);
    i0 = min(i0, size - 1);

    float4 c00 = LoadClamped(i0, size);
    float4 c10 = LoadClamped(int2(i1.x, i0.y), size);
    float4 c01 = LoadClamped(int2(i0.x, i1.y), size);
    float4 c11 = LoadClamped(i1, size);
    float4 top = lerp(c00, c10, f.x);
    float4 bottom = lerp(c01, c11, f.x);
    return lerp(top, bottom, f.y);
}

uint Pack(float r, float g, float b)
{
    uint rb = (uint)clamp(r + 0.5, 0.0, 255.0);
    uint gb = (uint)clamp(g + 0.5, 0.0, 255.0);
    uint bb = (uint)clamp(b + 0.5, 0.0, 255.0);
    return (255u << 24) | (rb << 16) | (gb << 8) | bb;
}

[numthreads(8, 8, 1)]
void CSMain(uint3 id : SV_DispatchThreadID)
{
    int2 pixel = (int2)id.xy;
    int2 size = (int2)Size;
    if (pixel.x >= size.x || pixel.y >= size.y) return;

    float2 p = float2(pixel) + 0.5;
    float d = SdfRoundRect(p, Size, Radius);
    float2 n = Gradient(p, Size, Radius);
    float edge = SmoothStep(-Band, 0.0, d);
    float offset = Strength * edge * edge;
    float2 displacement = n * offset;

    float2 samplePosition = (p + Margin) * Scale;
    float2 ox = displacement * Scale;
    float spec = SpecularFactor(n, edge) * Specular;
    float rim = SmoothStep(-1.5, 0.0, d) * Rim;
    float shade = SmoothStep(-8.0, 0.0, d) * max(n.y, 0.0) * InnerShadow;
    float add = (spec + rim) * 255.0;
    float keep = 1.0 - shade;

    float4 color;
    int2 sourceSize = (int2)SourceSize;
    if (Chromatic <= 0.0001)
    {
        color = SampleBilinear(samplePosition + ox, sourceSize);
    }
    else
    {
        float4 red = SampleBilinear(samplePosition + ox * (1.0 + Chromatic), sourceSize);
        float4 green = SampleBilinear(samplePosition + ox, sourceSize);
        float4 blue = SampleBilinear(samplePosition + ox * (1.0 - Chromatic), sourceSize);
        color = float4(red.r, green.g, blue.b, 1.0);
    }

    float3 rgb = color.rgb * 255.0 * keep + add;
    Output[pixel] = Pack(rgb.r, rgb.g, rgb.b);
}
";
}
