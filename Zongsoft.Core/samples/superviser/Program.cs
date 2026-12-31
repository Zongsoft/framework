using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

using Zongsoft.Common;
using Zongsoft.Terminals;
using Zongsoft.Components;

namespace Zongsoft.Samples;

internal class Program
{
	static async Task Main(string[] args)
	{
		using var superviser = new MySuperviser(new SupervisableOptions(TimeSpan.FromSeconds(10), 5));

		// 只有启用了重连的采集器才需要在两轮监测之间保留。
		var retries = new Dictionary<string, (MySupervisable Collector, System.Threading.Timer Timer)>();

		superviser.Unsupervised += (_, args) =>
		{
			var collector = (MySupervisable)args.Observable;

			lock(retries)
			{
				if((args.Reason == SupervisableReason.Failed || args.Reason == SupervisableReason.Inactived) &&
					retries.TryGetValue(collector.Name, out var retry) && ReferenceEquals(retry.Collector, collector))
				{
					retry.Timer.Change(2000, Timeout.Infinite);
					Terminal.WriteLine($"{collector.Name} will reconnect in 2 seconds.");
				}
				else
					Release(collector);
			}
		};

		Register("S1", new SupervisableOptions());
		Register("S2", new SupervisableOptions(3));
		Register("S3", new SupervisableOptions(TimeSpan.FromSeconds(30), -1));
		Register("S4", new SupervisableOptions(TimeSpan.FromSeconds(30), 3));
		Register("S5");

		var executor = Terminal.Console.Executor;
		executor.Command("help", context =>
		{
			context.Output.WriteLine(CommandOutletColor.DarkYellow, "create NAME [--lifecycle:5s] [--errors:1] [--reconnect]");
			context.Output.WriteLine("open / pause / resume [NAME]  Start, pause or resume data reports.");
			context.Output.WriteLine("heartbeat [NAME]              Send one heartbeat without sampling.");
			context.Output.WriteLine("error [NAME] [--round:1]      Report one or more errors.");
			context.Output.WriteLine("close [NAME]                  Complete supervision from the collector.");
			context.Output.WriteLine("remove NAME                   Cancel supervision or a pending reconnect.");
			context.Output.WriteLine("info [NAME]                   Show collector status.");
			context.Output.WriteLine("reset / exit                  Clear all collectors or quit.");
		});

		executor.Command("info", context =>
		{
			var content = CommandOutletContent.Create()
				.AppendLine(CommandOutletColor.Gray, new string('·', 70))
				.Append(CommandOutletColor.DarkMagenta, $"Lifecycle: ")
				.Append(CommandOutletColor.DarkYellow, superviser.Options.Lifecycle)
				.Append(CommandOutletColor.DarkGray, ",\t")
				.Append(CommandOutletColor.DarkMagenta, $"Error Limit: ")
				.Append(CommandOutletColor.DarkYellow, superviser.Options.ErrorLimit)
				.Append(CommandOutletColor.DarkGray, ",\t")
				.Append(CommandOutletColor.DarkMagenta, $"Timestamp: ")
				.Append(CommandOutletColor.DarkYellow, DateTime.Now.ToString("HH:mm:ss.fff"))
				.AppendLine(CommandOutletColor.DarkGray, ".")
				.AppendLine(CommandOutletColor.Gray, new string('·', 70));

			context.Output.Write(content);

			ForEach(context.Arguments, collector => context.Output.WriteLine(collector));
		});

		executor.Command("open", Resume);
		executor.Command("resume", Resume);
		executor.Command("pause", context => ForEach(context.Arguments, collector => collector.Pause()));
		executor.Command("heartbeat", context => ForEach(context.Arguments, collector => collector.Heartbeat()));
		executor.Command("close", context => Stop(context.Arguments, complete: true));
		executor.Command("reset", _ => Stop());

		executor.Command("remove", context =>
		{
			if(context.Arguments.IsEmpty)
				context.Output.WriteLine("Usage: remove NAME");
			else
				Stop(context.Arguments);
		});

		executor.Command("error", context =>
		{
			var round = context.Options.GetValue("round", 1);

			ForEach(context.Arguments, collector =>
			{
				for(int i = 0; i < round; i++)
					collector.Error();
			});
		});

		executor.Command("create", context =>
		{
			if(context.Arguments.IsEmpty)
				return;

			var options = new SupervisableOptions(
				context.Options.GetValue("lifecycle", TimeSpan.FromSeconds(60)),
				context.Options.GetValue("errors", 3));

			foreach(var argument in context.Arguments)
				Register(argument, options, context.Options.Contains("reconnect"));
		});

		var splash = CommandOutletContent.Create()
			.AppendLine(CommandOutletColor.Gray, new string('·', 60))
			.AppendLine(CommandOutletColor.Cyan, $"Welcome to the Superviser & Supervisable sample.".Justify(60))
			.AppendLine(CommandOutletColor.Gray, new string('·', 60));

		try
		{
			await executor.RunAsync(splash);
		}
		finally
		{
			Stop();
		}

		void Resume(CommandContext context) => ForEach(context.Arguments, collector => collector.Resume());

		void Register(string name, SupervisableOptions options = null, bool reconnect = false)
		{
			lock(retries)
			{
				if(retries.ContainsKey(name))
				{
					Terminal.WriteLine($"The specified '{name}' was not registered.");
					return;
				}

				var collector = new MySupervisable(name, options);
				if(Attach(collector) && reconnect)
				{
					using var flow = ExecutionContext.IsFlowSuppressed() ? default : ExecutionContext.SuppressFlow();
					retries.Add(name, (collector, new System.Threading.Timer(_ => Reconnect(collector))));
				}
			}
		}

		void Reconnect(MySupervisable collector)
		{
			lock(retries)
			{
				// 已移除或被同名实例替换的采集器不再重连。
				if(!ReferenceEquals(retries.GetValueOrDefault(collector.Name).Collector, collector))
					return;

				collector.Open();
				if(Attach(collector))
					Terminal.WriteLine($"{collector.Name} reconnected.");
			}
		}

		bool Attach(MySupervisable collector)
		{
			try
			{
				var handle = superviser.Supervise(collector.Name, collector);
				if(ReferenceEquals(handle.Observable, collector))
					return true;

				// 同键注册返回现有凭证，不能取消其他实例的监测。
				Terminal.WriteLine($"The specified '{collector.Name}' was not registered.");
			}
			catch(Exception error)
			{
				Terminal.WriteLine(CommandOutletColor.DarkRed, error.Message);
			}

			Release(collector);
			return false;
		}

		void Release(MySupervisable collector)
		{
			if(retries.TryGetValue(collector.Name, out var retry) && ReferenceEquals(retry.Collector, collector))
			{
				retries.Remove(collector.Name);
				retry.Timer.Dispose();
			}

			collector.Dispose();
		}

		void Stop(string[] names = null, bool complete = false)
		{
			lock(retries)
			{
				if(names == null || names.Length == 0)
				{
					if(complete)
						ForEach(names, collector => collector.Close());
					else
						superviser.Clear();

					names = [.. retries.Keys];
				}
				else
				{
					foreach(var name in names)
					{
						if(complete && superviser[name] is MySupervisable collector)
							collector.Close();
						else if(!superviser.Unsupervise(name) && !retries.ContainsKey(name))
							Terminal.WriteLine($"The specified '{name}' supervisable object does not exist.");
					}
				}

				// 等待重连的实例已经离开监测器，需要单独释放。
				foreach(var name in names)
				{
					if(retries.TryGetValue(name, out var retry))
						Release(retry.Collector);
				}
			}
		}

		void ForEach(string[] names, Action<MySupervisable> action)
		{
			if(names == null || names.Length == 0)
			{
				foreach(MySupervisable collector in superviser)
					action(collector);

				return;
			}

			foreach(var name in names)
			{
				lock(retries)
				{
					if(superviser[name] is MySupervisable collector)
						action(collector);
					else if(retries.ContainsKey(name))
						Terminal.WriteLine($"{name} is waiting to reconnect.");
					else
						Terminal.WriteLine($"The specified '{name}' supervisable object does not exist.");
				}
			}
		}
	}
}
