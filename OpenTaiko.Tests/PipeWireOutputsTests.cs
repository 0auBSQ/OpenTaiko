using System;
using System.Linq;
using OpenTaiko;
using Xunit;

namespace OpenTaikoTests;

public class PipeWireOutputsTests {
	private const string Dump = """
		[
		  {"id":30,"type":"PipeWire:Interface:Metadata","props":{"metadata.name":"default"},"metadata":[]},
		  {"id":51,"info":{"props":{"media.class":"Audio/Device","device.bus-path":"pci-0000:22:00.0-usb-0:2.4:1.0"}}},
		  {"id":58,"info":{"props":{"media.class":"Audio/Device","device.bus-path":"pci-0000:8a:00.4-usb-0:1:1.0"}}},
		  {"id":60,"info":null},
		  {"id":70,"info":{"props":{"media.class":"Audio/Sink","node.name":"dac","node.description":"DAC","device.id":51,"device.profile.name":"stereo"}}},
		  {"id":71,"info":{"props":{"media.class":"Audio/Sink","node.name":"dac.2","node.description":"DAC","device.id":58,"device.profile.name":"stereo"}}},
		  {"id":72,"info":{"props":{"media.class":"Audio/Sink","node.name":"virtual"}}},
		  {"id":73,"info":{"props":{"media.class":"Audio/Source","node.name":"microphone"}}}
		]
		""";

	[Fact]
	public void OutputsOfTheSameModelAreToldApart() {
		var outputs = PipeWireOutputs.Parse(Dump);
		Assert.Equal(["dac", "dac.2", "virtual"], outputs.Select(output => output.Name));
		Assert.Equal(new[] { "USB 2.4: DAC", "USB 1: DAC", "virtual" }, PipeWireOutputs.Labels(outputs));
		Assert.Equal(new[] { "1: Same", "2: Same", "Other" }, PipeWireOutputs.Labels([new("a", "Same", ""), new("b", "Same", ""), new("c", "Other", "")]));
	}

	[Fact]
	public void AChosenOutputIsFoundAtItsPortWhenTheNamesWereSwapped() {
		var outputs = PipeWireOutputs.Parse(Dump);
		string port = outputs[0].Port;
		Assert.Equal("dac", PipeWireOutputs.CurrentName(outputs, "dac", port));
		Assert.Equal("dac", PipeWireOutputs.CurrentName(outputs, "dac.2", port));
		Assert.Equal("dac.2", PipeWireOutputs.CurrentName(outputs, "dac.2", ""));          // set by hand
		Assert.Equal("dac.2", PipeWireOutputs.CurrentName(outputs, "dac.2", "elsewhere")); // not plugged in
	}

	[Fact]
	public void AShownListIsQueriedAgainEveryFewSeconds() {
		Assert.True(PipeWireOutputs.RefreshDue(long.MinValue, 0));   // the first time at once
		Assert.False(PipeWireOutputs.RefreshDue(1000, 1000 + PipeWireOutputs.RefreshMs - 1));
		Assert.True(PipeWireOutputs.RefreshDue(1000, 1000 + PipeWireOutputs.RefreshMs));
	}

	[Theory]
	[InlineData(48000, 256, 32, 2048)]
	[InlineData(192000, 1024, 128, 8192)]
	[InlineData(44100, 300, 32, 2048)]
	public void BuffersSuitTheRateAndIncludeTheSetOne(int rate, int current, int smallest, int largest) {
		int[] buffers = CConfigOptionBuilder.PipeWireBuffers(rate, current);
		Assert.Equal(smallest, buffers[0]);
		Assert.Equal(largest, buffers[^1]);
		Assert.Contains(current, buffers);
	}

	[Fact]
	public void AnotherRateKeepsTheLengthOfTheBuffer() {
		Assert.Equal(1024, CConfigOptionBuilder.SameLengthBuffer(256, 48000, 192000));
		Assert.Equal(256, CConfigOptionBuilder.SameLengthBuffer(1024, 192000, 48000));
		Assert.Equal(512, CConfigOptionBuilder.SameLengthBuffer(32, 48000, 768000));
		Assert.Contains(12345, CConfigOptionBuilder.PipeWireRates(12345));
	}
}
