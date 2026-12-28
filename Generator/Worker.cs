using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace TPRandomizer
{
    public class Worker
    {
        private IServiceProvider provider;

        // This constructor is called automatically by dependency injection
        // stuff when we create the instance in Program.cs
        public Worker(IServiceProvider provider)
        {
            this.provider = provider;
        }

        public void Run(string[] args)
        {
            Global.Init(provider);

            // Set default to "en" so it is consistent regardless of the
            // system's language.
            Res.UpdateCultureInfo("en");

            string str;
            byte[] bytes;

            string command = args[0];

            switch (command)
            {
                case "generate2":
                {
                    // seedId, settingsString, isRaceSeed, seed
                    string seed = "";
                    if (args.Length > 4)
                    {
                        seed = args[4];
                    }
                    Randomizer.CreateInputJson(args[1], args[2], args[3], seed);
                    break;
                }
                case "generate_resolved_iso_data":
                {
                    if (args.Length != 3)
                        throw new ArgumentException("Expected seed id and file creation settings.");
                    var data = Randomizer.GenerateResolvedIsoData(args[1], args[2]);
                    using (Stream output = Console.OpenStandardOutput())
                        data.WriteFrame(output);
                    break;
                }
                // Web server startup checks that a rebuilt generator can load the
                // configured race secret. No digest, secret, or seed data is emitted.
                case "check_race_security":
                    if (args.Length != 1 || Global.seedHashSecret.Length < 32)
                        throw new InvalidOperationException("Invalid race security configuration.");
                    Console.Write("TPR_RACE_SECURITY_V1");
                    break;
                case "print_ui_data":
                    Console.WriteLine(Helper.GetUiDataJson());
                    break;
                case "print_seed_gen_results":
                {
                    // seedId

                    // Note: we need to use fancier printing rather than just
                    // Console.WriteLine in order for advanced unicode
                    // characters such as '♂' to be passed correctly.
                    str = Randomizer.GetSeedGenResultsJson(args[1]);
                    bytes = Encoding.UTF8.GetBytes(str);
                    using (Stream myOutStream = Console.OpenStandardOutput())
                    {
                        myOutStream.Write(bytes, 0, bytes.Length);
                    }
                    break;
                }
                // "dangerously_print_full_race_spoiler" should only ever be
                // called by a human manually from the command line. The website
                // must never call this code.
                case "dangerously_print_full_race_spoiler":
                    // seedId
                    str = Randomizer.GetSeedGenResultsJson(args[1], true);
                    bytes = Encoding.UTF8.GetBytes(str);
                    using (Stream myOutStream = Console.OpenStandardOutput())
                    {
                        myOutStream.Write(bytes, 0, bytes.Length);
                    }
                    break;
                default:
                    throw new Exception("Unrecognized command.");
            }
        }

        private class Helper
        {
            private class UiData
            {
                public SortedDictionary<string, int> checksList { get; }
                public List<LogicTricks.UiDisplay> tricksList { get; }

                public UiData()
                {
                    checksList = CheckIdClass.GetUiNameToIdNumDict();
                    tricksList = LogicTricks.GetUiDisplayTricks();
                }
            }

            public static string GetUiDataJson()
            {
                return JsonConvert.SerializeObject(new UiData());
            }
        }
    }
}
