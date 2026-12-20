using System.Runtime.InteropServices;

namespace Sv2AudioCapture;

[StructLayout(LayoutKind.Sequential, Pack = 2)]
internal struct WaveFormat
{
    public ushort Tag, Channels;
    public uint Rate, AverageBytes;
    public ushort BlockAlign, Bits, ExtraSize;
}

[ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioClient
{
    void Initialize(int shareMode, uint flags, long duration, long period, IntPtr format, IntPtr session);
    void GetBufferSize(out uint frames);
    void GetStreamLatency(out long latency);
    void GetCurrentPadding(out uint padding);
    void IsFormatSupported(int shareMode, IntPtr format, out IntPtr nearest);
    void GetMixFormat(out IntPtr format);
    void GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
    void Start();
    void Stop();
    void Reset();
    void SetEventHandle(IntPtr handle);
    void GetService(in Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object result);
}

[ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioCaptureClient
{
    void GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong position, out ulong qpc);
    void ReleaseBuffer(uint frames);
    void GetNextPacketSize(out uint frames);
}

[ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IActivateAudioInterfaceAsyncOperation
{
    void GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object? activated);
}

[ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IActivateAudioInterfaceCompletionHandler
{
    void ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation);
}

[ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAgileObject { }

internal static class Wasapi
{
    private const uint Loopback = 0x00020000;
    private const uint AutoConvertPcm = 0x80000000;
    private const uint SrcDefaultQuality = 0x08000000;
    private static readonly Guid AudioClientId = typeof(IAudioClient).GUID;
    private static readonly Guid AudioCaptureClientId = typeof(IAudioCaptureClient).GUID;


    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessActivation
    {
        public int ActivationType;
        public uint ProcessId;
        public int LoopbackMode;
    }

    // PROPVARIANT VT_BLOB has a nested count and pointer, with native alignment.
    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        public int Size;
        public IntPtr Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant
    {
        public ushort Type, Reserved1, Reserved2, Reserved3;
        public Blob Blob;
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class Completion : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly TaskCompletionSource<IAudioClient> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation)
        {
            try
            {
                operation.GetActivateResult(out int hr, out object? client);
                Marshal.ThrowExceptionForHR(hr);
                Result.TrySetResult((IAudioClient)client!);
            }
            catch (Exception error)
            {
                Result.TrySetException(error);
            }
        }
    }

    [DllImport("Mmdevapi.dll", ExactSpelling = true, CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void ActivateAudioInterfaceAsync(string path, in Guid iid, in PropVariant parameters,
        IActivateAudioInterfaceCompletionHandler completion, out IActivateAudioInterfaceAsyncOperation operation);

    public static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
            Marshal.ReleaseComObject(value);
    }

    private static unsafe IAudioClient ActivateProcess(int pid)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348))
            throw new PlatformNotSupportedException("Process loopback requires Windows build 20348 or later.");
        var activation = new ProcessActivation { ActivationType = 1, ProcessId = (uint)pid, LoopbackMode = 0 };
        var parameters = new PropVariant
        {
            Type = 65, // VT_BLOB
            Blob = new Blob { Size = sizeof(ProcessActivation), Data = (IntPtr)(&activation) }
        };
        var completion = new Completion();
        ActivateAudioInterfaceAsync("VAD\\Process_Loopback", AudioClientId, parameters, completion, out var operation);
        try
        {
            return completion.Result.Task.WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult();
        }
        finally
        {
            Release(operation);
        }
    }



    // Adapted from this workstation's music-production-kit/tools/sv2/native/Wasapi.cs.
    // Deliberately no device fallback. Only the explicitly selected process is audible to this code.
    public static unsafe void Follow(int pid, Action<float,float> set, Func<bool> keep, Action ready)
    {
        var client=ActivateProcess(pid);
        IAudioCaptureClient? stream=null;
        try {
            var fmt=new WaveFormat{Tag=1,Channels=2,Rate=48000,AverageBytes=192000,Bits=16,BlockAlign=4};
            client.Initialize(0,Loopback | AutoConvertPcm | SrcDefaultQuality,1_000_000,0,(IntPtr)(&fmt),IntPtr.Zero);
            client.GetService(AudioCaptureClientId,out var obj);
            stream=(IAudioCaptureClient)obj;client.Start();ready();
            long seen=Environment.TickCount64;
            var singing=new WindowSill.SingingLevel();
            while(keep()){
                stream.GetNextPacketSize(out uint next);
                while(next>0){
                    stream.GetBuffer(out var buf,out uint num,out uint flags,out _,out _);
                    try{
                        if((flags&2)!=0||buf==IntPtr.Zero)set(0,0);
                        else {
                            var (op,form)=singing.Measure(new ReadOnlySpan<short>((void*)buf,(int)num*2));
                            set(op,form);
                        }
                        seen=Environment.TickCount64;
                    } finally {stream.ReleaseBuffer(num);}
                    stream.GetNextPacketSize(out next);
                }
                long gap=Environment.TickCount64-seen;
                if(gap>76)set(0,0);
                if(gap>12000)return; // A device switch can leave a silent, open client.
                Thread.Sleep(8);
            }
        } finally {
            try{client.Stop();}catch{}
            Release(stream);Release(client);set(0,0);
        }
    }
}
