// Entry point: sets up logging, loads JSON config, and starts hosted services.
using LoadBalancer.App.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

var builder = Host.CreateDefaultBuilder(args)
	.UseSerilogLogging()
	.ConfigureServices((context, services) =>
	{
		// Require a config path and register services via extensions to keep Program.cs tidy
		if (args.Length < 1)
		{
			Console.Error.WriteLine("Config path required. Usage: LoadBalancer.App <path-to-config.json>");
			Environment.Exit(2);
			return; // unreachable, but keeps compiler happy
		}
		// Build a dedicated configuration from the provided file
		IConfigurationRoot fileConfig;
		try
		{
			fileConfig = new ConfigurationBuilder()
				.AddJsonFile(args[0], optional: false, reloadOnChange: false)
				.Build();
		}
		catch (Exception ex)
		{
			Console.Error.WriteLine($"Failed to load configuration from '{args[0]}': {ex.Message}");
			Environment.Exit(2);
			return; // unreachable
		}

		services
			.AddLoadBalancerConfig(fileConfig)
			.AddLoadBalancerCore()
			.AddLoadBalancerHostedService();
	});

await builder.RunConsoleAsync();
