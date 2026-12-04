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
	public void DuplicateDescriptionsShowDevicePathsOrNodeNames() {
		const string dump = """
		[
		  {"info":{"props":{"media.class":"Audio/Sink","node.name":"sink-a","node.description":"USB DAC","device.bus_path":"usb-a"}}},
		  {"info":{"props":{"media.class":"Audio/Sink","node.name":"sink-b","node.description":"USB DAC","device.bus_path":"usb-b"}}},
		  {"info":{"props":{"media.class":"Audio/Sink","node.name":"sink-c","node.description":"USB DAC"}}},
		  {"info":{"props":{"media.class":"Audio/Sink","node.name":"other","node.description":"Speakers"}}}
		]
		""";
		var caps = PipeWireCapabilities.Parse(dump, _ => "");
		Assert.Equal(new[] { "Speakers", "Output (1)", "Output (2)", "Output (3)" }, caps.SinkLabels());
	}

	[Fact]
	public void ParentDevicePathsDistinguishIdenticalUsbDevicesAfterRenumbering() {
		const string dump = """
		[
		  {"id":57,"type":"PipeWire:Interface:Device","info":{"props":{"device.bus-path":"pci-0000:8a:00.4-usb-0:1:1.0"}}},
		  {"id":89,"type":"PipeWire:Interface:Device","info":{"props":{"device.bus-path":"pci-0000:22:00.0-usb-0:2.4:1.0"}}},
		  {"id":73,"info":{"props":{"media.class":"Audio/Sink","node.name":"smsl","node.description":"SMSL USB AUDIO Analog Stereo","device.id":57,"device.profile.name":"analog-stereo"}}},
		  {"id":121,"info":{"props":{"media.class":"Audio/Sink","node.name":"smsl.2","node.description":"SMSL USB AUDIO Analog Stereo","device.id":89,"device.profile.name":"analog-stereo"}}}
		]
		""";
		var caps = PipeWireCapabilities.Parse(dump, _ => "");
		Assert.Equal(new[] { "USB 1", "USB 2.4" }, caps.SinkLabels());
		string target = caps.SinkTarget(caps.Sinks[1]);
		var renamed = PipeWireCapabilities.Parse(dump.Replace("\"smsl\"", "\"temporary\"").Replace("\"smsl.2\"", "\"smsl\"").Replace("\"temporary\"", "\"smsl.2\""), _ => "");
		Assert.Equal("smsl", renamed.ResolveSinkName(target));
	}

	[Fact]
	public void UsbSelectionSurvivesNodeRenamingAndKeepsLegacyTargets() {
		const string firstDump = """
		[{"info":{"props":{"media.class":"Audio/Sink","node.name":"sink-a","node.description":"USB DAC","device.bus_path":"pci-1-usb-0:2.4:1.0","device.profile.name":"analog-stereo","device.api":"alsa","alsa.card":2,"alsa.device":0}}}]
		""";
		var first = PipeWireCapabilities.Parse(firstDump, _ => Descriptor);
		string target = first.SinkTarget(first.Sinks[0]);
		var renamed = PipeWireCapabilities.Parse(firstDump.Replace("sink-a", "sink-b"), _ => Descriptor, target);
		Assert.Equal("sink-b", renamed.ResolveSinkName(target));
		Assert.Equal(new[] { 44100, 48000, 192000, 768000 }, renamed.Rates);
		Assert.Equal("sink-a", renamed.ResolveSinkName("sink-a"));
		Assert.Equal(target, PipeWireCapabilities.Parse("[]", _ => "").ResolveSinkName(target));
	}

	[Fact]
	public void AmbiguousBusAndProfileFallBackToNodeName() {
		const string dump = """
		[
		  {"info":{"props":{"media.class":"Audio/Sink","node.name":"sink-a","node.description":"USB DAC","device.bus_path":"usb-a","device.profile.name":"stereo"}}},
		  {"info":{"props":{"media.class":"Audio/Sink","node.name":"sink-b","node.description":"USB DAC","device.bus_path":"usb-a","device.profile.name":"stereo"}}}
		]
		""";
		var caps = PipeWireCapabilities.Parse(dump, _ => "");
		Assert.Equal(new[] { "Output (1)", "Output (2)" }, caps.SinkLabels());
		Assert.Equal("sink-a", caps.SinkTarget(caps.Sinks[0]));
	}

	[Fact]
	public void VirtualOutputWithoutUsbMetadataRemainsSelectable() {
		const string dump = """
		[{"info":{"props":{"media.class":"Audio/Sink","node.name":"openface_mixer_playback","node.description":"Openface Mixer Playback"}}}]
		""";
		var caps = PipeWireCapabilities.Parse(dump, _ => throw new InvalidOperationException(), "openface_mixer_playback");
		Assert.Equal(new[] { "Openface Mixer Playback" }, caps.SinkLabels());
		Assert.Equal("openface_mixer_playback", caps.SinkTarget(caps.Sinks[0]));
		Assert.Empty(caps.Rates);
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
	public void FindsDistinctLiveDevicePaths() {
		string? description = Environment.GetEnvironmentVariable("OPENTAIKO_TEST_PIPEWIRE_DUPLICATE_DESCRIPTION");
		if (string.IsNullOrEmpty(description)) return;
		var caps = PipeWireCapabilities.Query();
		var matches = Array.FindAll(caps.Sinks, sink => sink.Description == description);
		Assert.True(matches.Length >= 2);
		Assert.All(matches, sink => {
			Assert.False(string.IsNullOrEmpty(sink.BusPath));
			Assert.StartsWith("pw-bus:", caps.SinkTarget(sink));
			Assert.Equal(sink.Name, caps.ResolveSinkName(caps.SinkTarget(sink)));
		});
		Assert.Equal(matches.Length, Array.FindAll(caps.SinkLabels(), label => label.StartsWith("USB ", StringComparison.Ordinal)).Length);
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