using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace OpenTaikoTests.Gl {
	/// <summary>Thrown by a GL test that cannot run on this machine: the test is reported as skipped.</summary>
	public sealed class GlSkip : Exception { public GlSkip(string reason) : base(reason) { } }

	[AttributeUsage(AttributeTargets.Method)]
	[XunitTestCaseDiscoverer("OpenTaikoTests.Gl.GlTheoryDiscoverer", "OpenTaiko.Tests")]
	public sealed class GlTheoryAttribute : TheoryAttribute { }

	public sealed class GlTheoryDiscoverer : TheoryDiscoverer {
		public GlTheoryDiscoverer(IMessageSink sink) : base(sink) { }
		protected override IEnumerable<IXunitTestCase> CreateTestCasesForDataRow(ITestFrameworkDiscoveryOptions options, ITestMethod method, IAttributeInfo theory, object[] row)
			=> new[] { new GlTestCase(DiagnosticMessageSink, options.MethodDisplayOrDefault(), options.MethodDisplayOptionsOrDefault(), method, row) };
	}

	public sealed class GlTestCase : XunitTestCase {
		[Obsolete("for the serializer")] public GlTestCase() { }
		public GlTestCase(IMessageSink sink, TestMethodDisplay display, TestMethodDisplayOptions options, ITestMethod method, object[] row) : base(sink, display, options, method, row) { }
		public override async Task<RunSummary> RunAsync(IMessageSink sink, IMessageBus bus, object[] args, ExceptionAggregator errors, CancellationTokenSource stop) {
			var filter = new Filter(bus);
			var summary = await base.RunAsync(sink, filter, args, errors, stop);
			summary.Failed -= filter.Skipped; summary.Skipped += filter.Skipped;
			return summary;
		}
		private sealed class Filter : IMessageBus {
			private readonly IMessageBus _bus;
			public int Skipped;
			public Filter(IMessageBus bus) { _bus = bus; }
			public void Dispose() { }
			public bool QueueMessage(IMessageSinkMessage message) {
				if (message is not ITestFailed f || f.ExceptionTypes.FirstOrDefault() != typeof(GlSkip).FullName) return _bus.QueueMessage(message);
				Skipped++;
				return _bus.QueueMessage(new TestSkipped(f.Test, f.Messages.FirstOrDefault() ?? ""));
			}
		}
	}

	/// <summary>The GL work of one backend, done once in a child process.</summary>
	internal sealed class GlRun {
		private static readonly TimeSpan Limit = TimeSpan.FromMinutes(45);

		/// <summary>Backend and ES 3 minor version by run name.</summary>
		public static readonly Dictionary<string, (string Backend, int Minor)> Names = new() { ["gl"] = ("gl", 1), ["d3d11"] = ("d3d11", 1), ["vulkan"] = ("vulkan", 1), ["gl_es30"] = ("gl", 0) };
		private static readonly Dictionary<string, GlRun> s_runs = new();
		public static GlRun For(string name) { lock (s_runs) return s_runs.TryGetValue(name, out var run) ? run : s_runs[name] = new GlRun(name); }

		public string Folder { get; }
		private readonly Dictionary<string, (string State, string Text)> _checks = new();
		private readonly string _end;

		private GlRun(string name) {
			string all = Path.Combine(Path.GetTempPath(), "OpenTaiko.Tests");
			Directory.CreateDirectory(all);
			foreach (string old in Directory.GetDirectories(all)) if (Directory.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) try { Directory.Delete(old, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
			Folder = Path.Combine(all, $"{Environment.ProcessId}-{name}-{Guid.NewGuid():N}");
			Directory.CreateDirectory(Folder);

			var (backend, minor) = Names[name];
			string dotnet = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "../../..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
			var start = new ProcessStartInfo(File.Exists(dotnet) ? dotnet : "dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true, WorkingDirectory = AppContext.BaseDirectory };
			foreach (string a in new[] { typeof(GlRun).Assembly.Location, "checks", backend, Folder, "--minor", minor.ToString() }) start.ArgumentList.Add(a);
			var said = new StringBuilder();
			using var child = new Process { StartInfo = start };
			child.OutputDataReceived += (_, e) => { lock (said) said.AppendLine(e.Data); };
			child.ErrorDataReceived += (_, e) => { lock (said) said.AppendLine(e.Data); };
			child.Start(); child.BeginOutputReadLine(); child.BeginErrorReadLine();
			bool done = child.WaitForExit(Limit);
			if (!done) { child.Kill(true); child.WaitForExit(); }
			lock (said) _end = done ? $"the GL process ended with code {child.ExitCode}\n{said}" : $"the GL process was stopped after {Limit.TotalMinutes} minutes\n{said}";

			string log = Path.Combine(Folder, "checks.jsonl");
			if (File.Exists(log)) foreach (string line in File.ReadLines(log)) {
				var w = JsonSerializer.Deserialize<string[]>(line)!;
				_checks[w[1]] = (w[0], w[2]);
			}
		}

		/// <summary>Passes, skips or fails like the check did in the child process.</summary>
		public void Check(string name) {
			if (_checks.TryGetValue("context", out var context)) throw new GlSkip(context.Text);
			if (!_checks.TryGetValue(name, out var check) || check.State == "start") Assert.Fail($"{name} did not finish: {_end}");
			if (check.State == "skip") throw new GlSkip(check.Text);
			if (check.State != "ok") Assert.Fail(check.Text);
		}
	}
}
