using System;

namespace KlsEyelashes
{
    internal static class Log
    {
        static string _prefix = "[kls-eyelashes] ";
        public static void Bind(string id) => _prefix = "[" + (string.IsNullOrEmpty(id) ? "kls-eyelashes" : id) + "] ";
        public static void Info(string msg) { try { Console.WriteLine(_prefix + msg); } catch { } }
        public static void Error(string msg) { try { Console.Error.WriteLine(_prefix + "ERR: " + msg); } catch { } }
    }
}
