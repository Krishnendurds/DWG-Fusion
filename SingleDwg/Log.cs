using System;
using System.Diagnostics;
using System.IO;

namespace SingleDwg
{
    /// <summary>Appends timing lines to %TEMP%\SingleDwg.log, to find out which step of an export is slow.</summary>
    internal static class Log
    {
        private static readonly string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SingleDwg.log");

        public static T Time<T>(string step, Func<T> action)
        {
            var watch = Stopwatch.StartNew();
            try { return action(); }
            finally { Write(step + ": " + watch.Elapsed.TotalSeconds.ToString("F1") + "s"); }
        }

        public static void Time(string step, Action action) => Time<object>(step, () => { action(); return null; });

        public static void Write(string line)
        {
            try { File.AppendAllText(Path, DateTime.Now.ToString("HH:mm:ss") + "  " + line + Environment.NewLine); } catch (IOException) { }
        }
    }
}
