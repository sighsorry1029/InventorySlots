using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// A single-process probe owns one unique folder until Main returns. Set
// VALHEIM_KEEP_TEST_ARTIFACTS=1 to retain it for inspection.
internal static class ProbeWorkspace
{
    internal static string Root { get; private set; } = "";
    private const int MaxDiagnosticChars = 65536;

    private sealed class ErrorLog : TextWriter
    {
        private readonly TextWriter output;
        internal readonly StringBuilder Text = new StringBuilder();
        internal ErrorLog(TextWriter output) { this.output = output; }
        public override Encoding Encoding => output.Encoding;
        public override void Write(char value)
        {
            output.Write(value);
            if (Text.Length < MaxDiagnosticChars) Text.Append(value);
        }
        public override void Flush() => output.Flush();
    }

    internal static int Run(string prefix, Func<int> test)
    {
        if (string.IsNullOrEmpty(prefix) || Path.GetFileName(prefix) != prefix || prefix.IndexOf(':') >= 0)
            throw new ArgumentException("Expected a file name prefix.", nameof(prefix));
        string path = Path.Combine(Path.GetFullPath(Path.GetTempPath()), prefix + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(path)) throw new IOException("Test workspace already exists: " + path);
        var folder = Directory.CreateDirectory(path);
        if ((folder.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Refusing a linked test folder: " + path);
        string marker = Path.Combine(path, ".mono-running");
        using var lease = File.Open(marker, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        string retain = Path.Combine(path, ".keep-artifacts");
        if (Environment.GetEnvironmentVariable("VALHEIM_KEEP_TEST_ARTIFACTS") == "1")
            File.Create(retain).Dispose();
        var original = System.Console.Error;
        var errors = new ErrorLog(original);
        int exit = 1;
        Root = path;
        try
        {
            System.Console.SetError(errors);
            exit = test();
            return exit;
        }
        catch (Exception error)
        {
            errors.Text.AppendLine(error.ToString());
            throw;
        }
        finally
        {
            System.Console.SetError(original);
            Root = "";
            try
            {
                var folders = new List<DirectoryInfo> { new DirectoryInfo(path) };
                var files = new List<FileInfo>();
                for (int i = 0; i < folders.Count; i++)
                {
                    var dir = folders[i];
                    if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("Unexpected link: " + dir.FullName);
                    foreach (var item in dir.EnumerateFileSystemInfos())
                    {
                        if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                            throw new IOException("Unexpected link: " + item.FullName);
                        if (item is DirectoryInfo child) folders.Add(child);
                        else if (item.FullName != marker) files.Add((FileInfo)item);
                    }
                }

                bool keep = File.Exists(retain);
                if (exit != 0)
                {
                    using var log = new StreamWriter(File.Open(Path.Combine(path, "failure.txt"), FileMode.CreateNew, FileAccess.Write));
                    log.WriteLine("Probe exit: " + exit);
                    log.Write(errors.Text.ToString(0, Math.Min(errors.Text.Length, MaxDiagnosticChars)));
                }
                if (keep || exit != 0) original.WriteLine("Test diagnostics retained: " + path);
                if (!keep)
                {
                    foreach (var file in files) file.Delete();
                    for (int i = folders.Count - 1; i > 0; i--) folders[i].Delete(false);
                }
                lease.Dispose();
                File.Delete(marker);
                if (!keep && exit == 0) folders[0].Delete(false);
            }
            catch (Exception error)
            {
                // Keep the original result and never retry with a recursive delete.
                original.WriteLine("Could not clean " + path + ": " + error.Message);
            }
        }
    }
}
