using System;
using System.ComponentModel;
using System.Diagnostics;

using Zongsoft.Configuration;

namespace Zongsoft.Data;

internal static class TestPod
{
	public static T GetSettings<T>(string name, IConnectionSettingsDriver<T> driver, Func<string, T> create) where T : IConnectionSettings
	{
		var variable = $"ZONGSOFT_{name.ToUpperInvariant()}_TEST_CONNECTION_STRING";
		var connectionString = Environment.GetEnvironmentVariable(variable);

		if(!string.IsNullOrWhiteSpace(connectionString))
			return driver.GetSettings(connectionString);

		return create(Global.IsTestingEnabled ? GetCredential(name, variable) : null);
	}

	private static string GetCredential(string driver, string variable)
	{
		var message = $"Start the {driver} test pod or set {variable} to use a disposable database.";

		try
		{
			using var process = Process.Start(new ProcessStartInfo("podman")
			{
				ArgumentList = { "exec", $"zongsoft.data.test.{driver}-{driver}", "cat", "/tmp/test-credential" },
				UseShellExecute = false,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				CreateNoWindow = true,
			});

			if(!process.WaitForExit(10000))
			{
				process.Kill(true);
				throw new TimeoutException(message);
			}

			var credential = process.StandardOutput.ReadToEnd().Trim();
			return process.ExitCode == 0 && credential.Length > 0 ? credential : throw new InvalidOperationException(message);
		}
		catch(Win32Exception exception)
		{
			throw new InvalidOperationException(message, exception);
		}
	}
}
