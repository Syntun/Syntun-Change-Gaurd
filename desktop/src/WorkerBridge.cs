using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SyntunChangeGuard
{
    internal sealed class WorkerBridge : IDisposable
    {
        private readonly string root;
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private Process process;
        private StreamWriter input;
        private string stderr = "";
        private bool disposed;
        public WorkerBridge(string rootFolder) { root = rootFolder; }
        private void Start()
        {
            if (disposed) throw new ObjectDisposedException("WorkerBridge");
            if (process != null && !process.HasExited) return;
            Stop();
            string python = Path.Combine(root, "runtime", "python.exe");
            if (!File.Exists(python)) python = Path.Combine(root, ".venv", "Scripts", "python.exe");
            if (!File.Exists(python))
                throw new InvalidOperationException("ابتدا Setup.bat را اجرا کن تا محیط برنامه آماده شود.");
            ProcessStartInfo info = new ProcessStartInfo
            {
                FileName = python,
                Arguments = "-u \"" + Path.Combine(root, "backend", "worker.py") + "\"",
                WorkingDirectory = root,
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            info.EnvironmentVariables["PYTHONUTF8"] = "1";
            info.EnvironmentVariables["TOKENIZERS_PARALLELISM"] = "false";
            stderr = "";
            process = new Process { StartInfo = info };
            process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (!String.IsNullOrEmpty(e.Data))
                {
                    lock (gate) { stderr = (stderr + "\n" + e.Data); if (stderr.Length > 5000) stderr = stderr.Substring(stderr.Length - 5000); }
                }
            };
            process.Start();
            process.BeginErrorReadLine();
            input = new StreamWriter(process.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true };
        }
        public async Task<AnalysisResult> RequestAsync(object request)
        {
            await gate.WaitAsync();
            try
            {
                Start();
                await input.WriteLineAsync(Json.Write(request));
                Task<string> read = process.StandardOutput.ReadLineAsync();
                if (await Task.WhenAny(read, Task.Delay(180000)) != read)
                { Stop(); throw new TimeoutException("بررسی بیش از سه دقیقه طول کشید. متن یا تعداد نمونه‌ها را کمتر کن و دوباره بررسی کن."); }
                string line = await read;
                if (line == null) throw new InvalidOperationException("موتور بررسی بسته شد.\n" + stderr);
                AnalysisResult result = Json.Read<AnalysisResult>(line);
                if (result == null || !result.ok) throw new InvalidOperationException(result == null ? "پاسخ موتور نامعتبر بود." : result.error);
                return result;
            }
            catch { Stop(); throw; }
            finally { gate.Release(); }
        }
        private void Stop()
        {
            if (process != null)
            {
                try { if (!process.HasExited) process.Kill(); } catch { }
                process.Dispose(); process = null;
            }
            input = null;
        }
        public void Dispose() { disposed = true; Stop(); }
    }
}
