using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Zongsoft.Upgrading.Tests;

public class CommandTest : IDisposable
{
	private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

	[Theory]
	[InlineData(null, "sample")]
	[InlineData("--edition:", "sample")]
	[InlineData("--edition:stable", "sample-stable")]
	public async Task Pack(string edition, string name)
	{
		var directory = _directory.CreateSubdirectory("Release/net11.0/plugins/site");
		File.WriteAllText(Path.Combine(directory.FullName, "Main.plugin"), "plugin");

		string[] arguments = ["pack", "--name:sample", "--version:1.2.3", "--platform:linux", "--framework:net11.0", "--compilation:Release", "--source:./$(compilation)/$(framework)", "--output:../../", "plugins"];
		Assert.Equal(0, await this.RunAsync(edition == null ? arguments : [.. arguments, edition]));

		var file = Path.Combine(_directory.FullName, name + "@1.2.3_linux-x64.zip");

		using(var archive = ZipFile.OpenRead(file))
			Assert.Equal("plugins/site/Main.plugin", Assert.Single(archive.Entries).FullName);

		var manifest = Path.ChangeExtension(file, ".manifest");
		var checksum = (string)XDocument.Load(manifest).Root.Attribute("checksum");
		Assert.NotEmpty(checksum);
		Assert.Equal(0, await this.RunAsync("checksum", Path.GetFileName(file)));
		Assert.Equal(checksum, (string)XDocument.Load(manifest).Root.Attribute("checksum"));
		Assert.NotEqual(0, await this.RunAsync("checksum", Path.GetFileName(file), "missing.zip"));
	}

	[Fact]
	public async Task Defaults()
	{
		File.WriteAllText(Path.Combine(_directory.FullName, "input.txt"), "input");
		string[] arguments = ["pack", "--name:sample", "--version:1.2.3", "--platform:linux", "--framework:net11.0"];
		Assert.Equal(0, await this.RunAsync(arguments));

		var file = Assert.Single(_directory.GetFiles("*.zip"));

		using(var archive = ZipFile.OpenRead(file.FullName))
			Assert.Equal("input.txt", Assert.Single(archive.Entries).FullName);

		Assert.NotEqual(0, await this.RunAsync(arguments));
		Assert.NotEqual(0, await this.RunAsync([.. arguments, "--overwrite", "$(undefined_test_variable)"]));
		Assert.True(File.Exists(file.FullName));
		Assert.Single(_directory.GetFiles("*.manifest"));
	}

	[Fact]
	public async Task Failure()
	{
		Assert.NotEqual(0, await this.RunAsync("pack", "--name:sample", "--version:1.2.3", "--platform:linux"));
		Assert.NotEqual(0, await this.RunAsync("pack", "--name:sample", "--version:1.2.3", "--platform:linux", "--framework:net11.0", "--source:missing"));
		Assert.NotEqual(0, await this.RunAsync("checksum", "missing.zip"));
		Assert.NotEqual(0, await this.RunAsync("publish", "--channel:web", "--url:http://127.0.0.1:1", "missing.zip"));
		Assert.Empty(_directory.GetFiles());
	}

	private async Task<int> RunAsync(params string[] arguments)
	{
		var start = new ProcessStartInfo("dotnet")
		{
			WorkingDirectory = _directory.FullName,
			UseShellExecute = false,
		};

		start.ArgumentList.Add(typeof(Normalizer).Assembly.Location);

		foreach(var argument in arguments)
			start.ArgumentList.Add(argument);

		using var process = Process.Start(start);
		using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
		await process.WaitForExitAsync(cancellation.Token);
		return process.ExitCode;
	}

	public void Dispose()
	{
		_directory.Delete(true);
		GC.SuppressFinalize(this);
	}
}
