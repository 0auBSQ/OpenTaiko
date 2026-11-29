using System;
using OpenTaiko;
using Xunit;

namespace OpenTaiko.Tests;

public class PipeWireCapabilitiesTests {
	private const string Dump = """
	[
	  {"props":{"metadata.name":"default"},"metadata":[{"key":"default.audio.sink","value":{"name":"usb-sink"}}]},
	  {"props":{"metadata.name":"settings"},"metadata":[{"key":"clock.allowed-rates","value":"[ 48000 ]"},{"key":"clock.rate","value":48000},{"key":"clock.min-quantum","value":32},{"key":"clock.max-quantum","value":512},{"key":"clock.force-quantum","value":0}]},
	  {"info":{"props":{"media.class":"Audio/Sink","node.name":"usb-sink","node.description":"USB DAC","device.api":"alsa","alsa.card":2,"alsa.device":0}}},
	  {"info":{"props":{"media.class":"Audio/Sink","node.name":"other-sink","node.description":"Other DAC","device.api":"alsa","alsa.card":3,"alsa.device":0}}}
	]
	""";

	private const string Descriptor = """
	Playback:
	  Interface 1
	    Altset 1
	    Format: S32_LE
	    Channels: 2
	    Rates: 44100, 48000, 192000, 768000
	  Interface 1
	    Altset 2
	    Format: DSD_U32_BE
	    Channels: 2
	    Rates: 48000, 96000
	Capture:
	    Format: S16_LE
	    Channels: 2
	    Rates: 32000
	""";

	[Fact]
	public void FindsOnlyExplicitPcmRatesAndGraphQuantums() {
		var caps = PipeWireCapabilities.Parse(Dump, file => {
			Assert.Equal("/proc/asound/card2/stream0", file);
			return Descriptor;
		});
		Assert.Equal(new[] { 44100, 48000, 192000, 768000 }, caps.Rates);
		Assert.Equal(new[] { "other-sink", "usb-sink" }, Array.ConvertAll(caps.Sinks, sink => sink.Name));
		Assert.Equal(new[] { 32, 64, 128, 256, 512 }, caps.Quantums);
		Assert.Equal(new[] { 128, 256, 512, 1024, 2048 }, caps.StreamFrames(192000));
		Assert.Equal(new[] { 29, 59, 118, 235, 470 }, caps.StreamFrames(44100));
	}

	[Fact]
	public void ExplicitTargetUsesThatDeviceForRates() {
		var caps = PipeWireCapabilities.Parse(Dump, file => {
			Assert.Equal("/proc/asound/card3/stream0", file);
			return "Playback:\n Altset 1\n Format: S16_LE\n Channels: 2\n Rates: 48000, 96000";
		}, "other-sink");
		Assert.Equal(new[] { 48000, 96000 }, caps.Rates);
	}

	[Fact]
	public void ForcedQuantumIsTheOnlyChoice() {
		var caps = PipeWireCapabilities.Parse(Dump.Replace("\"clock.force-quantum\",\"value\":0", "\"clock.force-quantum\",\"value\":128"), _ => Descriptor);
		Assert.Equal(new[] { 128 }, caps.Quantums);
	}

	[Fact]
	public void DoesNotGuessContinuousRatesOrMissingDevices() {
		Assert.Empty(PipeWireCapabilities.ParseUsbPlaybackRates("Playback:\n Altset 1\n Format: S16_LE\n Channels: 2\n Rates: 44100 - 768000 (continuous)"));
		Assert.Empty(PipeWireCapabilities.Parse(Dump, _ => throw new System.IO.IOException()).Rates);
		Assert.Equal(new[] { 96000 }, PipeWireCapabilities.ParseUsbPlaybackRates("Playback:\n Altset 1\n Format: S24_3LE\n Channels: 2\n Rates: 96000"));
	}

	[Fact]
	public void FindsExpectedRatesOnLiveDevice() {
		string? expected = Environment.GetEnvironmentVariable("OPENTAIKO_TEST_PIPEWIRE_RATES");
		if (string.IsNullOrEmpty(expected)) return;
		var caps = PipeWireCapabilities.Query();
		foreach (string rate in expected.Split(','))
			Assert.Contains(int.Parse(rate), caps.Rates);
		Assert.NotEmpty(caps.StreamFrames(192000));
	}
}