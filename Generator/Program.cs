using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace TPRandomizer
{
    static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            // Keep stdout reserved for the binary IPC frame, including startup diagnostics.
            if (
                args.Length > 0
                && (args[0] == "generate_resolved_iso_data")
            )
                Console.SetOut(Console.Error);

            // Register encoding provider so we can encode to win-1252 and shift-JIS.
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            // Prepare localization service before entering the main part of the
            // code.

            HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

            builder.Services.AddLocalization(options =>
            {
                // This path is added to the root "Generator" dir to find
                // the folder which contains the resx files.
                options.ResourcesPath = "Translations";
            });
            builder.Services.AddSingleton<Translations>();

            IHost host = builder.Build();

            Worker worker = ActivatorUtilities.CreateInstance<Worker>(host.Services);
            worker.Run(args);
        }
    }
}
