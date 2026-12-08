using System;
using System.IO;
using System.Net;
using System.Net.Http;
using Playnite.SDK;

namespace RecompLauncherLibrary
{
    public static class ExtraMetadataDownloader
    {
        private static readonly ILogger logger = LogManager.GetLogger();
        private static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

        /// <summary>Downloads an image to &lt;directory&gt;\&lt;fileName&gt;, creating the folder if needed.</summary>
        public static void Download(string url, string directory, string fileName)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var bytes = http.GetByteArrayAsync(url).GetAwaiter().GetResult();
                if (bytes.Length == 0)
                {
                    return;
                }

                Directory.CreateDirectory(directory);
                var target = Path.Combine(directory, fileName);
                var temp = target + ".tmp";
                File.WriteAllBytes(temp, bytes);
                if (File.Exists(target))
                {
                    File.Delete(target);
                }
                File.Move(temp, target);
                logger.Info("Saved RecompLauncher image: " + target);
            }
            catch (Exception e)
            {
                logger.Error(e, "Failed to download " + fileName + " from " + url);
            }
        }
    }
}
