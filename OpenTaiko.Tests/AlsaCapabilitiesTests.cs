using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using OpenTaiko;
using Xunit;

namespace OpenTaiko.Tests;

public class AlsaCapabilitiesTests {
        [Fact]
        public void ChoicesPreserveUnavailableSettingsWithoutGuessing() {
                var missing = AlsaCapabilities.MakeChoices(Array.Empty<int>(), 48000, "Hz", "Current rate unavailable");
                Assert.Equal(new[] { "Current rate unavailable" }, missing.Labels);
                Assert.Equal(0, missing.Current);
                Assert.Equal(1, missing.Offset);

                var unsupported = AlsaCapabilities.MakeChoices(new[] { 44100, 96000 }, 48000, "Hz", "Current rate unavailable");
                Assert.Equal(new[] { "Current rate unavailable", "44100 Hz", "96000 Hz" }, unsupported.Labels);
                Assert.Equal(1, unsupported.Offset);

                var supported = AlsaCapabilities.MakeChoices(new[] { 44100, 48000 }, 48000, "Hz", "unavailable");
                Assert.Equal(1, supported.Current);
                Assert.Equal(0, supported.Offset);
        }

        [Fact]
        public void NullPluginProbesSupportedRatesAndBuffers() {
                if (!OperatingSystem.IsLinux() || !NativeLibrary.TryLoad("libasound.so.2", out IntPtr library)) return;
                NativeLibrary.Free(library);
                var capabilities = AlsaCapabilities.Query("null", 48000);
                Assert.True(capabilities.Available);
                Assert.Contains(48000, capabilities.Rates);
                Assert.Contains(256, capabilities.Frames);
                Assert.Contains(capabilities.Devices, device => device.Name == "default");

                var unsupported = AlsaCapabilities.Query("null", 12345);
                Assert.Empty(unsupported.Frames);
        }

        [Fact]
        public void DefaultDeviceOffersRequestedRateAndBuffer() {
                if (!OperatingSystem.IsLinux() || Environment.GetEnvironmentVariable("OPENTAIKO_TEST_ALSA") != "1") return;
                var capabilities = AlsaCapabilities.Query("default", 192000);
                Assert.Contains(192000, capabilities.Rates);
                Assert.Contains(128, capabilities.Frames);
        }

        [Fact]
        public void AlsaAndPipeWireSettingsRoundTripIndependently() {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                var defaults = new CConfigIni();
                Assert.False(defaults.bUseAlsa);
                Assert.Equal("default", defaults.sAlsaDevice);
                Assert.Equal(48000, defaults.nAlsaSampleRate);
                Assert.Equal(256, defaults.nAlsaBufferFrames);

                var config = new CConfigIni {
                        bUseAlsa = true, nAlsaSampleRate = 192000, nAlsaBufferFrames = 512, sAlsaDevice = "hw:CARD=test,DEV=0",
                        bUsePipeWire = false, nPipeWireSampleRate = 44100, nPipeWireQuantum = 128, sPipeWireTarget = "test-sink",
                };
                string filePath = Path.Combine(Path.GetTempPath(), $"opentaiko-alsa-{Guid.NewGuid():N}.ini");
                try {
                        config.tExport(filePath);
                        var loaded = new CConfigIni();
                        loaded.LoadFromFile(filePath);
                        Assert.True(loaded.bUseAlsa);
                        Assert.Equal(192000, loaded.nAlsaSampleRate);
                        Assert.Equal(512, loaded.nAlsaBufferFrames);
                        Assert.Equal("hw:CARD=test,DEV=0", loaded.sAlsaDevice);
                        Assert.False(loaded.bUsePipeWire);
                        Assert.Equal(44100, loaded.nPipeWireSampleRate);
                        Assert.Equal(128, loaded.nPipeWireQuantum);
                        Assert.Equal("test-sink", loaded.sPipeWireTarget);
                } finally { File.Delete(filePath); }
        }
}