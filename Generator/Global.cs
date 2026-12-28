using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace TPRandomizer
{
    public class Global
    {
        private static IServiceProvider provider;
        public static string outputPath { get; }
        public static string rootPath { get; }
        private static readonly bool isProduction =
            Environment.GetEnvironmentVariable("TPRGEN_ENV") == "production"
            || Environment.GetEnvironmentVariable("NODE_ENV") == "production";
        private static readonly string developmentRaceSecret = Environment.GetEnvironmentVariable(
            "TPRGEN_DEV_SEEDHASH_SECRET"
        );
        private static readonly string expectedOutputRoot = Environment.GetEnvironmentVariable(
            "TPRGEN_EXPECTED_OUTPUT_ROOT"
        );
        private static readonly Lazy<byte[]> raceSecret = new Lazy<byte[]>(LoadRaceSecret);
        public static byte[] seedHashSecret
        {
            get { return raceSecret.Value; }
        }

        private static byte[] LoadRaceSecret()
        {
            string value = isProduction
                ? File.ReadAllText("/run/secrets/seedhash_secret", Encoding.UTF8).Trim()
                : developmentRaceSecret;
            if (
                String.IsNullOrEmpty(value)
                || value != value.Trim()
                || Encoding.UTF8.GetByteCount(value) < 32
                || value.Any(Char.IsControl)
            )
                throw new InvalidOperationException("Race seed secret is missing or invalid.");
            return Encoding.UTF8.GetBytes(value);
        }

        public static string imageVersion { get; }
        public static string gitCommit { get; }

        static Global()
        {
            string envFileDir = InitEnv();

            rootPath = ResolvePath(
                envFileDir,
                Environment.GetEnvironmentVariable("TPRGEN_GENERATOR_ROOT")
            );
            outputPath = ResolvePath(
                envFileDir,
                Environment.GetEnvironmentVariable("TPRGEN_VOLUME_ROOT")
            );

            imageVersion = Environment.GetEnvironmentVariable("IMAGE_VERSION");
            if (isProduction && String.IsNullOrEmpty(imageVersion))
            {
                throw new Exception("Did not find IMAGE_VERSION in environment variables.");
            }

            gitCommit = Environment.GetEnvironmentVariable("GIT_COMMIT");
            if (isProduction && String.IsNullOrEmpty(gitCommit))
            {
                throw new Exception("Did not find GIT_COMMIT in environment variables.");
            }

            // The legacy dotenv file must not silently direct the generator's
            // private records somewhere other than the web server's checked root.
            if (!String.IsNullOrEmpty(expectedOutputRoot))
            {
                var comparison = OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase
                    : StringComparison.Ordinal;
                if (
                    !String.Equals(
                        Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputPath)),
                        Path.TrimEndingDirectorySeparator(Path.GetFullPath(expectedOutputRoot)),
                        comparison
                    )
                )
                    throw new InvalidOperationException(
                        "Generator output root does not match server configuration."
                    );
            }

            Directory.CreateDirectory(outputPath);
        }

        public static void Init(IServiceProvider providerIn)
        {
            provider = providerIn;
        }

        public static IServiceProvider GetServiceProvider()
        {
            return provider;
        }

        public static string CombineOutputPath(params string[] paths)
        {
            return paths.Aggregate(outputPath, (acc, p) => Path.Combine(acc, p));
        }

        public static string CombineRootPath(params string[] paths)
        {
            return paths.Aggregate(rootPath, (acc, p) => Path.Combine(acc, p));
        }

        private static string InitEnv()
        {
            string path = Assembly.GetEntryAssembly().Location;

            string desiredFilename = ".env.development";
            if (isProduction)
            {
                desiredFilename = "/env_config";
            }

            while (true)
            {
                path = Path.GetDirectoryName(path);
                if (path == null)
                {
                    throw new Exception("Unable to find environment config.");
                }

                string outputConfigPath = Path.Join(path, desiredFilename);
                if (File.Exists(outputConfigPath))
                {
                    Util.DotEnv.Load(outputConfigPath);
                    return path;
                }
            }
        }

        private static string ResolvePath(string path1, string path2)
        {
            if (Path.IsPathRooted(path2))
            {
                return Path.GetFullPath(path2);
            }
            return Path.Join(path1, path2);
        }
    }
}
