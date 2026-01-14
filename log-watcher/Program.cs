using System.Text.RegularExpressions;
using Prometheus;

namespace SentinelWatcher
{
    class Program
    {
        static void Main(string[] args)
        {
            // 1. Konfiguration laden
            string logPath = Environment.GetEnvironmentVariable("LOG_PATH") ?? "/app/external-logs/access.log";
            string gatewayUrl = Environment.GetEnvironmentVariable("PUSHGATEWAY_URL") ?? "http://localhost:9091";

            Console.WriteLine("--- Sentinel Interceptor startet ---");
            Console.WriteLine($"Überwache Log-Pfad: {logPath}");
            Console.WriteLine($"Sende an Gateway: {gatewayUrl}");

            // 2. Metriken definieren (für die interne Verwaltung)
            var attackCounter = Metrics.CreateCounter("honeypot_attacks_total", "Anzahl erkannter Angriffe", 
                new CounterConfiguration { 
                    LabelNames = new[] { "ip", "path" } 
                });

            // 3. (Pusher wurde entfernt, da wir manuell per HttpClient senden)

            // 4. Warten auf Log-Datei
            while (!File.Exists(logPath))
            {
                Console.WriteLine("Warte darauf, dass Nginx die Log-Datei erstellt...");
                Thread.Sleep(3000);
            }

            // 5. Log-Watcher Logik
            var suspiciousPatterns = new[] { "/admin", "/.env", "/wp-login.php", "/config", "/etc/passwd" };

            try 
            {
                using var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream);

                stream.Seek(0, SeekOrigin.End);
                Console.WriteLine("Sentinel ist bereit und lauscht auf neue Einträge...");

                while (true)
                {
                    string? line = reader.ReadLine();

                    if (line != null)
                    {
                        var ipMatch = Regex.Match(line, @"^[^\s]+");
                        var pathMatch = Regex.Match(line, @"GET\s([^\s]+)\sHTTP");

                        if (ipMatch.Success && pathMatch.Success)
                        {
                            string ip = ipMatch.Value;
                            string path = pathMatch.Groups[1].Value;

                            if (suspiciousPatterns.Any(p => path.Contains(p, StringComparison.OrdinalIgnoreCase)))
                            {
                                Console.WriteLine($"[MATCH] Verdächtiger Pfad gefunden: {path} von {ip}");
                                
                                // Internen Counter hochzählen
                                attackCounter.WithLabels(ip, path).Inc();
                                
                                // Sofort per HTTP an Pushgateway senden
                                try 
                                {
                                    using (var client = new HttpClient())
                                    {
                                        // Wir senden den aktuellen Stand (1) für diese Kombination
                                        string metricPayload = $"honeypot_attacks_total{{ip=\"{ip}\",path=\"{path}\"}} 1\n";
                                        var content = new StringContent(metricPayload);
                                        
                                        // Wir fügen IP und Pfad (URL-encoded) in die URL des Pushgateways ein
                                        // So erkennt das Gateway jeden Angriff als eigenständigen Datensatz innerhalb des Jobs
                                        string encodedPath = Uri.EscapeDataString(path);
                                        var response = client.PostAsync($"{gatewayUrl}/metrics/job/sentinel_interceptor/ip/{ip}/path/{encodedPath}", content).Result;
                                        
                                        if (response.IsSuccessStatusCode)
                                            Console.WriteLine("[SUCCESS] Metrik an Pushgateway gesendet!");
                                        else
                                            Console.WriteLine($"[ERROR] Gateway Fehler: {response.StatusCode}");
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"[ERROR] Senden fehlgeschlagen: {ex.Message}");
                                }
                            }
                        }
                    }
                    else
                    {
                        Thread.Sleep(500);
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Kritischer Fehler: {ex.Message}");
            }
        }
    }
}