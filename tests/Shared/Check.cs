// Minimal test harness used while NuGet is unavailable. Replace with xUnit in P1-04.
static class Check
{
    private static int _passed, _failed;
    public static void That(bool condition, string name)
    {
        if (condition) Interlocked.Increment(ref _passed); // Some suites check in parallel.
        else { Interlocked.Increment(ref _failed); Console.WriteLine($"FAIL {name}"); }
    }
    public static int Summary(string suite)
    {
        Console.WriteLine($"{suite}: {_passed} passed, {_failed} failed");
        return _failed == 0 && _passed > 0 ? 0 : 1;
    }
}
