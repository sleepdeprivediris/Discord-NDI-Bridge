using System.Reflection;
using System.Runtime.InteropServices;

// Minimal NDI audio-sender bindings (NDI SDK 6 runtime: Processing.NDI.Lib.x64.dll).
// The DLL is installed with NDI Tools / the NDI Runtime (%NDI_RUNTIME_DIR_V6%) or the SDK (%NDILIB_REDIST_FOLDER%).
static class Ndi
{
    const string Lib = "ndi";

    // C# marks this "beforefieldinit"-free so the resolver is set before the first P/Invoke.
    static Ndi()
    {
        NativeLibrary.SetDllImportResolver(typeof(Ndi).Assembly, Resolve);
    }

    static IntPtr Resolve(string name, Assembly asm, DllImportSearchPath? path)
    {
        if (name != Lib) return IntPtr.Zero;
        const string dll = "Processing.NDI.Lib.x64.dll";

        // Next to the exe first, then wherever NDI Tools / the NDI Runtime / the SDK installed it.
        string?[] folders =
        [
            AppContext.BaseDirectory,
            Environment.GetEnvironmentVariable("NDI_RUNTIME_DIR_V6"),
            Environment.GetEnvironmentVariable("NDI_RUNTIME_DIR_V5"),
            Environment.GetEnvironmentVariable("NDILIB_REDIST_FOLDER"),
        ];
        foreach (var folder in folders)
        {
            if (string.IsNullOrEmpty(folder)) continue;
            var full = Path.Combine(folder, dll);
            if (File.Exists(full) && NativeLibrary.TryLoad(full, out var h1)) return h1;
        }
        if (NativeLibrary.TryLoad(dll, out var h2)) return h2;
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SendCreate
    {
        public IntPtr p_ndi_name;
        public IntPtr p_groups;
        [MarshalAs(UnmanagedType.U1)] public bool clock_video;
        [MarshalAs(UnmanagedType.U1)] public bool clock_audio;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AudioInterleaved16s
    {
        public int sample_rate;
        public int no_channels;
        public int no_samples;
        public long timecode;
        public int reference_level;
        public IntPtr p_data;
    }

    [DllImport(Lib)] [return: MarshalAs(UnmanagedType.U1)]
    static extern bool NDIlib_initialize();
    [DllImport(Lib)] static extern void NDIlib_destroy();
    [DllImport(Lib)] static extern IntPtr NDIlib_send_create(ref SendCreate create);
    [DllImport(Lib)] static extern void NDIlib_send_destroy(IntPtr instance);
    [DllImport(Lib)] static extern void NDIlib_util_send_send_audio_interleaved_16s(IntPtr instance, ref AudioInterleaved16s frame);

    public static void Init()
    {
        if (!NDIlib_initialize())
            throw new InvalidOperationException("NDIlib_initialize failed (is NDI Tools / the NDI runtime installed, and the CPU supported?)");
    }

    public static void Shutdown() => NDIlib_destroy();

    // One audio-only NDI source.
    public sealed class Sender : IDisposable
    {
        const long TimecodeSynthesize = long.MaxValue;
        IntPtr _instance;
        readonly IntPtr _name;
        readonly object _lock = new();   // NDI senders are not safe for concurrent calls

        public Sender(string name)
        {
            _name = Marshal.StringToCoTaskMemUTF8(name);
            var create = new SendCreate
            {
                p_ndi_name = _name,
                p_groups = IntPtr.Zero,
                clock_video = false,
                clock_audio = false,   // frames already arrive paced by Discord
            };
            _instance = NDIlib_send_create(ref create);
            if (_instance == IntPtr.Zero)
                throw new InvalidOperationException($"NDIlib_send_create failed for '{name}'");
        }

        public void Send(byte[] pcm16, int sampleRate, int channels)
        {
            if (pcm16.Length == 0) return;
            lock (_lock)
            {
                if (_instance == IntPtr.Zero) return;
                var handle = GCHandle.Alloc(pcm16, GCHandleType.Pinned);
                try
                {
                    var frame = new AudioInterleaved16s
                    {
                        sample_rate = sampleRate,
                        no_channels = channels,
                        no_samples = pcm16.Length / (2 * channels),
                        timecode = TimecodeSynthesize,
                        reference_level = 0,
                        p_data = handle.AddrOfPinnedObject(),
                    };
                    NDIlib_util_send_send_audio_interleaved_16s(_instance, ref frame);
                }
                finally { handle.Free(); }
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_instance != IntPtr.Zero) { NDIlib_send_destroy(_instance); _instance = IntPtr.Zero; }
                Marshal.FreeCoTaskMem(_name);
            }
        }
    }
}
