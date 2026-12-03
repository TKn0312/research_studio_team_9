using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;

namespace SpecSynthAI.Services
{
    /// <summary>
    /// Starts the team's Streamlit "Technical Companion" (companion_app.py, unchanged team file) on this computer only
    /// (http://127.0.0.1:8501), using the same backend folder and Python as the AI backend. If it is already running
    /// (for example from Team9_AI_Backend\Start-Companion-App.cmd) it is reused, not started twice.
    /// The app only reads the catalogue / cluster / staging databases.
    /// </summary>
    public static class CompanionLauncher
    {
        public const int Port = 8501;
        public static string Url => $"http://127.0.0.1:{Port}/";

        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };
        private static Process? _ours;

        /// <summary>True when the companion answers on 127.0.0.1:8501.</summary>
        public static async Task<bool> IsRunningAsync()
        {
            try
            {
                using HttpResponseMessage r = await Http.GetAsync(Url + "_stcore/health");
                return r.IsSuccessStatusCode;
            }
            catch { return false; }
        }

        /// <summary>The installed backend folder that holds companion_app.py (next to the add-in), or null.</summary>
        public static string? FindBackendDirectory()
        {
            string? env = Environment.GetEnvironmentVariable("SPECSYNTH_BACKEND_DIR");
            if (!string.IsNullOrWhiteSpace(env) && File.Exists(Path.Combine(env, "companion_app.py"))) return env;
            string? dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            for (int i = 0; i < 6 && !string.IsNullOrWhiteSpace(dir); i++)
            {
                string candidate = Path.Combine(dir, "SpecSynthAI_Backend");
                if (File.Exists(Path.Combine(candidate, "companion_app.py"))) return candidate;
                dir = Directory.GetParent(dir)?.FullName;
            }
            return null;
        }

        /// <summary>Makes sure the companion is running; waits up to <paramref name="timeout"/> for it to answer.
        /// Returns "" when it is ready, otherwise a plain-language problem.</summary>
        public static async Task<string> EnsureRunningAsync(TimeSpan timeout, Action<string>? progress = null)
        {
            if (await IsRunningAsync()) return "";

            if (_ours == null || _ours.HasExited)
            {
                string? backend = FindBackendDirectory();
                if (backend == null)
                    return "companion_app.py was not found next to the add-in. Run SpecSynthAI.ver2\\install.ps1 again.";
                string python = Path.Combine(backend, ".venv", "Scripts", "python.exe");
                string? envPy = Environment.GetEnvironmentVariable("SPECSYNTH_PYTHON_EXE");
                if (!string.IsNullOrWhiteSpace(envPy) && File.Exists(envPy)) python = envPy;
                if (!File.Exists(python))
                    return $"The backend's Python was not found ({python}). Run SpecSynthAI.ver2\\install.ps1 again.";

                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = python,
                        Arguments = $"-m streamlit run companion_app.py --server.port {Port} --server.address 127.0.0.1 " +
                                    "--server.headless true --browser.gatherUsageStats false",
                        WorkingDirectory = backend,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                    psi.Environment["PYTHONIOENCODING"] = "utf-8";
                    _ours = Process.Start(psi);
                    if (_ours == null) return "The companion app could not be started.";
                }
                catch (Exception ex)
                {
                    return "The companion app could not be started: " + ex.Message;
                }
            }

            progress?.Invoke("Starting the companion app… (the first start takes about 10–20 s)");
            DateTime end = DateTime.Now + timeout;
            while (DateTime.Now < end)
            {
                if (await IsRunningAsync()) return "";
                if (_ours != null && _ours.HasExited)
                    return $"The companion app stopped while starting (exit code {_ours.ExitCode}). " +
                           "Try Team9_AI_Backend\\Start-Companion-App.cmd to see the error.";
                await Task.Delay(700);
            }
            return "The companion app did not answer in time. Try again, or start Team9_AI_Backend\\Start-Companion-App.cmd.";
        }

        /// <summary>Stops the companion only if this add-in started it (called when Revit closes).</summary>
        public static void StopOurs()
        {
            try { if (_ours != null && !_ours.HasExited) _ours.Kill(entireProcessTree: true); }
            catch { /* already gone */ }
            _ours = null;
        }

        /// <summary>Opens a small local "starting…" page (dark brand) that waits for the companion and then switches to it,
        /// so the click gives feedback at once instead of a browser connection error.</summary>
        public static void OpenStartingPage()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpecSynthAI");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "ver2_companion_starting.html");
                File.WriteAllText(file, StartingPageHtml.Replace("{URL}", Url), new System.Text.UTF8Encoding(false));
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
            }
            catch
            {
                OpenInBrowser();
            }
        }

        // Polls the companion's own favicon (an image load works from a local file); switches as soon as it answers.
        private const string StartingPageHtml = """
<!DOCTYPE html>
<html lang="en"><head><meta charset="utf-8"><title>SpecSynth.AI · starting the companion…</title>
<style>
body{margin:0;height:100vh;display:flex;align-items:center;justify-content:center;background:#0A0A0B;color:#E6E9F2;font-family:Inter,'Segoe UI',sans-serif}
.box{max-width:520px;padding:32px}
.eyebrow{font-family:'IBM Plex Mono',Consolas,monospace;font-size:12px;letter-spacing:.12em;color:#8892B0;text-transform:uppercase}
h1{font-family:'Space Grotesk',Inter,sans-serif;font-weight:600;font-size:30px;margin:10px 0 12px}
h1 em{font-family:'Instrument Serif',Georgia,serif;font-style:italic;font-weight:400;color:#4361EE}
p{color:#8892B0;line-height:1.5;font-size:14px}
.bar{height:3px;background:#1B1F33;border-radius:2px;overflow:hidden;margin-top:22px}
.bar i{display:block;height:100%;width:30%;background:#4361EE;animation:s 1.2s ease-in-out infinite}
@keyframes s{0%{margin-left:-30%}100%{margin-left:100%}}
a{color:#4361EE}
#late{display:none;color:#FF5A6E}
</style></head><body><div class="box">
<div class="eyebrow">SpecSynth.AI · Technical Companion</div>
<h1>Starting the <em>companion</em>…</h1>
<p>The first start takes about 10–30 seconds. This page switches by itself when it is ready.</p>
<div class="bar"><i></i></div>
<p id="late">Still not ready after 90 s. Check the message in Revit, or start Team9_AI_Backend\Start-Companion-App.cmd. <a href="{URL}">Try the companion</a></p>
</div><script>
var url="{URL}",t0=Date.now();
function poll(){var i=new Image();i.onload=function(){location.replace(url)};i.onerror=function(){
if(Date.now()-t0>90000)document.getElementById('late').style.display='block';setTimeout(poll,1000)};
i.src=url+"favicon.png?t="+Date.now()}
poll();
</script></body></html>
""";

        public static void OpenInBrowser()
        {
            try { Process.Start(new ProcessStartInfo(Url) { UseShellExecute = true }); }
            catch { /* no browser */ }
        }
    }
}
