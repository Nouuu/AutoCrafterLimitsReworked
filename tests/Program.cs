using System;

namespace Tests
{
    internal static class Program
    {
        private static int _failures;

        private static int Main(string[] args)
        {
            GameCheck.Run(args[0], args[1]);
            LimitsFileTests.Run(args[2]);
            CraftScheduleTests.Run();
            return _failures;
        }

        internal static void Check(string name, bool ok)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
            _failures += ok ? 0 : 1;
        }
    }
}
