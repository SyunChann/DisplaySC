using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Vortice.Direct3D11;
using Vortice.Direct3D;
using Vortice.DXGI;

internal enum ConversionMode { Auto, Gpu, Cpu }

// GPU BGRA -> packed NV12. The encoder still consumes system-memory NV12;
// read back only the smaller NV12 buffer, not the whole BGRA desktop.
internal sealed unsafe class GpuNv12Converter : IDisposable
{
    private readonly ID3D11DeviceContext _context;
    private readonly int _width, _height, _size;
    private ID3D11ComputeShader? _shader;
    private ID3D11Texture2D? _source, _cursor;
    private ID3D11ShaderResourceView? _sourceView, _cursorView;
    private ID3D11Buffer? _output, _readback, _constants;
    private ID3D11UnorderedAccessView? _outputView;
    private byte[]? _lastShape;
    private const int CursorLimit = 512;
    public double LastReadbackMs { get; private set; }

    public GpuNv12Converter(ID3D11Device device, ID3D11DeviceContext context, int width, int height)
    {
        _context = context;
        _width = width; _height = height;
        _size = checked(width * height * 3 / 2);
        if (width < 4 || width % 4 != 0 || height < 2 || height % 2 != 0)
            throw new NotSupportedException("GPU 변환은 너비 4의 배수, 높이 짝수인 화면을 지원합니다.");
        try
        {
            _shader = device.CreateComputeShader(Compile());
            _source = device.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)width, Height = (uint)height, MipLevels = 1, ArraySize = 1,
                Format = Format.B8G8R8A8_UNorm, SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Default, BindFlags = BindFlags.ShaderResource,
            });
            _sourceView = device.CreateShaderResourceView(_source);
            _cursor = device.CreateTexture2D(new Texture2DDescription
            {
                Width = CursorLimit, Height = CursorLimit, MipLevels = 1, ArraySize = 1,
                Format = Format.R8G8B8A8_UInt, SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Dynamic, BindFlags = BindFlags.ShaderResource,
                CPUAccessFlags = CpuAccessFlags.Write,
            });
            _cursorView = device.CreateShaderResourceView(_cursor);
            // Each thread writes three disjoint uints (four Y bytes on each row and four UV bytes).
            _output = device.CreateBuffer(new BufferDescription((uint)_size, BindFlags.UnorderedAccess,
                ResourceUsage.Default, CpuAccessFlags.None, ResourceOptionFlags.BufferStructured, 4));
            _outputView = device.CreateUnorderedAccessView(_output,
                new UnorderedAccessViewDescription(UnorderedAccessViewDimension.Buffer, Format.Unknown, 0, (uint)_size / 4));
            _readback = device.CreateBuffer(new BufferDescription((uint)_size, BindFlags.None,
                ResourceUsage.Staging, CpuAccessFlags.Read));
            _constants = device.CreateBuffer(new BufferDescription(32, BindFlags.ConstantBuffer,
                ResourceUsage.Dynamic, CpuAccessFlags.Write));
        }
        catch { Dispose(); throw; }
    }

    public void Convert(ID3D11Texture2D texture, byte[] destination, byte[]? shape,
        int cursorX, int cursorY, int cw, int ch, int pitch, int type, bool visible)
    {
        if (texture.Description.Width != (uint)_width || texture.Description.Height != (uint)_height ||
            texture.Description.Format != Format.B8G8R8A8_UNorm || destination.Length != _size)
            throw new NotSupportedException("GPU 변환 입력 형식/크기가 변경되었습니다.");
        // Convert DXGI monochrome masks to per-pixel flags; preserve BGRA bytes for color/masked cursors.
        int rows = type == 1 ? ch / 2 : ch;
        visible = visible && shape != null && cw > 0 && rows > 0 && pitch > 0;
        if (visible)
        {
            if (cw > CursorLimit || rows > CursorLimit || (long)pitch * ch > shape!.Length ||
                (type == 1 ? pitch < (cw + 7) / 8 || ch % 2 != 0 : pitch < cw * 4) ||
                type is not (1 or 2 or 4))
                throw new NotSupportedException("GPU 커서 형식 미지원");
            if (!ReferenceEquals(shape, _lastShape))
            {
                var mappedCursor = _context.Map(_cursor!, 0, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
                try
                {
                    for (int y = 0; y < rows; y++)
                    {
                        var dest = new Span<byte>((byte*)mappedCursor.DataPointer + y * (int)mappedCursor.RowPitch, cw * 4);
                        if (type != 1) shape.AsSpan(y * pitch, cw * 4).CopyTo(dest);
                        else
                            for (int x = 0; x < cw; x++)
                            {
                                int bit = 0x80 >> (x & 7);
                                bool a = (shape[y * pitch + x / 8] & bit) != 0;
                                bool b = (shape[(y + rows) * pitch + x / 8] & bit) != 0;
                                dest[x * 4] = (byte)(a ? (b ? 3 : 0) : (b ? 2 : 1));
                                dest[x * 4 + 1] = dest[x * 4 + 2] = dest[x * 4 + 3] = 0;
                            }
                    }
                }
                finally { _context.Unmap(_cursor!, 0); }
                _lastShape = shape;
            }
        }
        var mapped = _context.Map(_constants!, 0, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
        try
        {
            int* p = (int*)mapped.DataPointer;
            p[0] = _width; p[1] = _height; p[2] = cursorX; p[3] = cursorY;
            p[4] = cw; p[5] = rows; p[6] = type; p[7] = visible ? 1 : 0;
        }
        finally { _context.Unmap(_constants!, 0); }

        _context.CopyResource(_source!, texture);
        _context.CSSetShader(_shader);
        try
        {
            _context.CSSetShaderResource(0, _sourceView);
            _context.CSSetShaderResource(1, _cursorView);
            _context.CSSetConstantBuffer(0, _constants);
            _context.CSSetUnorderedAccessView(0, _outputView);
            _context.Dispatch((uint)((_width / 4 + 15) / 16), (uint)((_height / 2 + 15) / 16), 1);
        }
        finally
        {
            _context.CSSetUnorderedAccessView(0, null);
            _context.CSSetShaderResource(0, null); _context.CSSetShaderResource(1, null);
            _context.CSSetConstantBuffer(0, null); _context.CSSetShader(null);
        }
        var read = Stopwatch.StartNew();
        _context.CopyResource(_readback!, _output!);
        var result = _context.Map(_readback!, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try { new ReadOnlySpan<byte>((void*)result.DataPointer, _size).CopyTo(destination); }
        finally { _context.Unmap(_readback!, 0); }
        LastReadbackMs = read.Elapsed.TotalMilliseconds;
    }

    public void Dispose()
    {
        _constants?.Dispose(); _readback?.Dispose(); _outputView?.Dispose(); _output?.Dispose();
        _cursorView?.Dispose(); _cursor?.Dispose(); _sourceView?.Dispose(); _source?.Dispose(); _shader?.Dispose();
    }

    // Exercise the exact shader using WARP (software D3D11) on a machine without an NVIDIA GPU.
    // This is a correctness test, not a GPU performance benchmark.
    internal static void SelfTest()
    {
        D3D11.D3D11CreateDevice(null, DriverType.Warp, DeviceCreationFlags.BgraSupport,
            new[] { FeatureLevel.Level_11_0 }, out ID3D11Device device, out ID3D11DeviceContext context).CheckError();
        using (device)
        using (context)
        using (var source = device.CreateTexture2D(new Texture2DDescription
        {
            Width = 8, Height = 4, MipLevels = 1, ArraySize = 1, Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Dynamic,
            BindFlags = BindFlags.ShaderResource, CPUAccessFlags = CpuAccessFlags.Write,
        }))
        using (var converter = new GpuNv12Converter(device, context, 8, 4))
        {
            var bgra = new byte[8 * 4 * 4];
            new Random(231).NextBytes(bgra);
            var m = context.Map(source, 0, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
            try {
                for (int y = 0; y < 4; y++)
                    bgra.AsSpan(y * 32, 32).CopyTo(new Span<byte>((byte*)m.DataPointer + y * (int)m.RowPitch, 32));
            }
            finally { context.Unmap(source, 0); }
            var actual = new byte[8 * 4 * 3 / 2];
            var expected = new byte[actual.Length];
            void Check(byte[] rgb)
            {
                fixed (byte* p = rgb) Program.BgraToNv12(p, 32, 8, 4, expected, 8, 4);
                if (!actual.AsSpan().SequenceEqual(expected))
                    throw new InvalidOperationException("GPU/CPU NV12 결과 불일치");
            }
            converter.Convert(source, actual, null, 0, 0, 0, 0, 0, 0, false);
            Check(bgra);
            var color = new byte[] { 20, 80, 250, 255, 200, 50, 70, 128 };
            converter.Convert(source, actual, color, 2, 1, 2, 1, 8, 2, true);
            var merged = (byte[])bgra.Clone();
            for (int x = 0; x < 2; x++)
                for (int c = 0; c < 3; c++)
                {
                    int off = (8 + 2 + x) * 4 + c;
                    int a = color[x * 4 + 3];
                    merged[off] = (byte)((color[x * 4 + c] * a + merged[off] * (255 - a)) / 255);
                }
            Check(merged);
            // 4 monochrome pixels: transparent, black, white, invert.
            var mono = new byte[] { 0x90, 0x30 };
            converter.Convert(source, actual, mono, 0, 0, 4, 2, 1, 1, true);
            merged = (byte[])bgra.Clone();
            for (int c = 0; c < 3; c++) { merged[4+c] = 0; merged[8+c] = 255; merged[12+c] ^= 255; }
            Check(merged);
            ServerLog.Info("GPU compute WARP self-test passed: NV12 and color/monochrome cursor");
        }
    }

    // Windows 11 includes D3DCompiler_47. Compile once per GPU converter/session.
    [DllImport("d3dcompiler_47.dll", CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    private static extern int D3DCompile(byte[] src, nuint size, string? name, IntPtr defines,
        IntPtr include, string entry, string target, uint flags1, uint flags2, out IntPtr code, out IntPtr errors);
    private static byte[] Compile()
    {
        byte[] src = Encoding.UTF8.GetBytes(Shader);
        int hr = D3DCompile(src, (nuint)src.Length, "DisplaySC-NV12", IntPtr.Zero, IntPtr.Zero,
            "main", "cs_5_0", 1u << 15, 0, out IntPtr code, out IntPtr errors);
        try
        {
            if (hr < 0)
                throw new InvalidOperationException("GPU 셰이더 컴파일 실패: " +
                    (errors == IntPtr.Zero ? $"0x{hr:X8}" : Encoding.UTF8.GetString(ReadBlob(errors)).TrimEnd('\0')));
            return ReadBlob(code);
        }
        finally
        {
            if (errors != IntPtr.Zero) Marshal.Release(errors);
            if (code != IntPtr.Zero) Marshal.Release(code);
        }
    }
    private static byte[] ReadBlob(IntPtr blob)
    {
        if (blob == IntPtr.Zero) throw new InvalidOperationException("셰이더 바이트코드 없음");
        var vtable = *(void***)blob;
        var pointer = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)vtable[3])(blob);
        var size = ((delegate* unmanaged[Stdcall]<IntPtr, nuint>)vtable[4])(blob);
        return new ReadOnlySpan<byte>((void*)pointer, checked((int)size)).ToArray();
    }

    private const string Shader = """
        Texture2D<float4> desktop : register(t0);
        Texture2D<uint4> cursor : register(t1);
        RWStructuredBuffer<uint> nv12 : register(u0);
        cbuffer Params : register(b0) {
            int width, height, cx, cy;
            int cw, ch, kind, visible;
        };
        uint3 pixel(int2 xy) {
            uint3 rgb = (uint3)round(saturate(desktop.Load(int3(xy,0)).rgb)*255.0);
            int2 p = xy-int2(cx,cy);
            if (visible != 0 && all(p>=0) && p.x<cw && p.y<ch) {
                uint4 s = cursor.Load(int3(p,0)); // stored B,G,R,A
                if (kind == 1) {
                    if (s.x == 1) rgb = 0;
                    else if (s.x == 2) rgb = 255;
                    else if (s.x == 3) rgb ^= 255;
                } else if (kind == 4 && s.w == 255) rgb ^= s.zyx;
                else if (s.w > 0) rgb = (s.zyx*s.w+rgb*(255-s.w))/255;
            }
            return rgb;
        }
        uint yval(uint3 p) { return (uint)(((66*(int)p.r+129*(int)p.g+25*(int)p.b+128)>>8)+16); }
        uint uval(uint3 p) { return (uint)(((-38*(int)p.r-74*(int)p.g+112*(int)p.b+128)>>8)+128); }
        uint vval(uint3 p) { return (uint)(((112*(int)p.r-94*(int)p.g-18*(int)p.b+128)>>8)+128); }
        uint pack4(uint a,uint b,uint c,uint d) { return a|(b<<8)|(c<<16)|(d<<24); }
        [numthreads(16,16,1)]
        void main(uint3 tid : SV_DispatchThreadID) {
            int x=(int)tid.x*4, y=(int)tid.y*2;
            if(x>=width || y>=height) return;
            uint3 p0=pixel(int2(x,y)), p1=pixel(int2(x+1,y)), p2=pixel(int2(x+2,y)), p3=pixel(int2(x+3,y));
            nv12[(y*width+x)/4]=pack4(yval(p0),yval(p1),yval(p2),yval(p3));
            nv12[((y+1)*width+x)/4]=pack4(yval(pixel(int2(x,y+1))),yval(pixel(int2(x+1,y+1))),
                yval(pixel(int2(x+2,y+1))),yval(pixel(int2(x+3,y+1))));
            nv12[(width*height+(y/2)*width+x)/4]=pack4(uval(p0),vval(p0),uval(p2),vval(p2));
        }
        """;
}
