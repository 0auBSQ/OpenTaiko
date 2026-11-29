using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace OpenTaiko;

internal sealed class AlsaCapabilities {
        internal record Device(string Name, string Label);
        internal record Choices(string[] Labels, int Current, int Offset);

        private static readonly int[] CandidateRates = { 44100, 48000, 88200, 96000, 176400, 192000, 352800, 384000, 705600, 768000 };
        private static readonly int[] CandidateFrames = { 32, 64, 128, 256, 512, 1024, 2048, 4096, 8192 };

        internal Device[] Devices { get; private set; } = { new("default", "default (ALSA plugin)") };
        internal int[] Rates { get; private set; } = Array.Empty<int>();
        internal int[] Frames { get; private set; } = Array.Empty<int>();
        internal bool Available { get; private set; }

        internal static Choices MakeChoices(int[] values, int current, string unit, string unavailable) {
                int index = Array.IndexOf(values, current);
                string[] labels = values.Select(value => $"{value} {unit}").ToArray();
                if (index < 0) labels = new[] { unavailable }.Concat(labels).ToArray();
                return new Choices(labels, Math.Max(index, 0), index < 0 ? 1 : 0);
        }

        internal static AlsaCapabilities Query(string device, int selectedRate) {
                var result = new AlsaCapabilities();
                if (!OperatingSystem.IsLinux()) return result;
                try {
                        result.Devices = GetDevices();
                        result.Probe(device, selectedRate);
                } catch (DllNotFoundException) {
                } catch (EntryPointNotFoundException) {
                }
                return result;
        }

        private static Device[] GetDevices() {
                var devices = new List<Device> { new("default", "default (ALSA plugin)") };
                if (snd_device_name_hint(-1, "pcm", out IntPtr hints) < 0 || hints == IntPtr.Zero) return devices.ToArray();
                try {
                        for (int index = 0; ; index++) {
                                IntPtr hint = Marshal.ReadIntPtr(hints, index * IntPtr.Size);
                                if (hint == IntPtr.Zero) break;
                                string? name = GetHint(hint, "NAME");
                                string? io = GetHint(hint, "IOID");
                                if (string.IsNullOrWhiteSpace(name) || (io != null && io != "Output") || devices.Any(item => item.Name == name)) continue;
                                string description = (GetHint(hint, "DESC") ?? "").Replace('\n', ' ').Replace('\r', ' ').Trim();
                                string label = string.IsNullOrEmpty(description) ? name : $"{name} - {description}";
                                if (name.StartsWith("hw:", StringComparison.Ordinal) || name.StartsWith("plughw:", StringComparison.Ordinal))
                                        label += " (direct hardware; may block other apps)";
                                devices.Add(new Device(name, label));
                        }
                } finally {
                        snd_device_name_free_hint(hints);
                }
                return devices.ToArray();
        }

        private static string? GetHint(IntPtr hint, string key) {
                IntPtr value = snd_device_name_get_hint(hint, key);
                if (value == IntPtr.Zero) return null;
                try { return Marshal.PtrToStringUTF8(value); }
                finally { free(value); }
        }

        private void Probe(string device, int selectedRate) {
                if (snd_pcm_open(out IntPtr pcm, device, 0, 1) < 0) return;
                try {
                        if (snd_pcm_hw_params_malloc(out IntPtr parameters) < 0) return;
                        try {
                                var rates = new List<int>();
                                foreach (int rate in CandidateRates) {
                                        if (snd_pcm_hw_params_any(pcm, parameters) < 0 ||
                                            snd_pcm_hw_params_set_access(pcm, parameters, 3) < 0 ||
                                            snd_pcm_hw_params_set_format(pcm, parameters, 2) < 0 ||
                                            snd_pcm_hw_params_set_channels(pcm, parameters, 2) < 0 ||
                                            snd_pcm_hw_params_set_rate(pcm, parameters, (uint)rate, 0) < 0) continue;
                                        rates.Add(rate);
                                        if (rate == selectedRate)
                                                Frames = CandidateFrames.Where(frames => snd_pcm_hw_params_test_buffer_size(pcm, parameters, (UIntPtr)(uint)frames) == 0).ToArray();
                                }
                                Rates = rates.ToArray();
                                Available = rates.Count > 0;
                        } finally { snd_pcm_hw_params_free(parameters); }
                } finally { snd_pcm_close(pcm); }
        }

        private const string Alsa = "libasound.so.2";
        [DllImport(Alsa, CallingConvention = CallingConvention.Cdecl)] private static extern int snd_device_name_hint(int card, [MarshalAs(UnmanagedType.LPUTF8Str)] string iface, out IntPtr hints);
        [DllImport(Alsa, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr snd_device_name_get_hint(IntPtr hint, [MarshalAs(UnmanagedType.LPUTF8Str)] string id);
        [DllImport(Alsa, CallingConvention = CallingConvention.Cdecl)] private static extern int snd_device_name_free_hint(IntPtr hints);
        [DllImport("libc", CallingConvention = CallingConvention.Cdecl)] private static extern void free(IntPtr ptr);
        [DllImport(Alsa, CallingConvention = CallingConvention.Cdecl)] private static extern int snd_pcm_open(out IntPtr pcm, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, int stream, int mode);
        [DllImport(Alsa, CallingConvention = CallingConvention.Cdecl)] private static extern int snd_pcm_close(IntPtr pcm);
        [DllImport(Alsa, CallingConvention = CallingConvention.Cdecl)] private static extern int snd_pcm_hw_params_malloc(out IntPtr parameters);
        [DllImport(Alsa, CallingConvention = CallingConvention.Cdecl)] private static extern void snd_pcm_hw_params_free(IntPtr parameters);
        [DllImport(Alsa, CallingConvention = CallingConvention.Cdecl)] private static extern int snd_pcm_hw_params_any(IntPtr pcm, IntPtr parameters);
        [DllImport(Alsa, CallingConvention = CallingConvention.Cdecl)] private static extern int snd_pcm_hw_params_set_access(IntPtr pcm, IntPtr parameters, int access);
        [DllImport(Alsa, CallingConvention = CallingConvention.Cdecl)] private static extern int snd_pcm_hw_params_set_format(IntPtr pcm, IntPtr parameters, int format);
        [DllImport(Alsa, CallingConvention = CallingConvention.Cdecl)] private static extern int snd_pcm_hw_params_set_channels(IntPtr pcm, IntPtr parameters, uint channels);
        [DllImport(Alsa, CallingConvention = CallingConvention.Cdecl)] private static extern int snd_pcm_hw_params_set_rate(IntPtr pcm, IntPtr parameters, uint rate, int direction);
        [DllImport(Alsa, CallingConvention = CallingConvention.Cdecl)] private static extern int snd_pcm_hw_params_test_buffer_size(IntPtr pcm, IntPtr parameters, UIntPtr frames);
}