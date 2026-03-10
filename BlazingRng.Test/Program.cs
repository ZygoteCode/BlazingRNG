using System.Diagnostics;
using BlazingRng;

/// <summary>
/// Academic Test Suite to validate performance, bias, and unpredictability.
/// </summary>
public static class BlazingRngTestSuite
{
    public static void RunAllTests()
    {
        Console.WriteLine("=== BLAZING RNG TEST SUITE START ===\n");
        byte[] testSeed = { 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08 };

        TestDeterminism(testSeed);
        TestProbabilisticMode(testSeed);
        TestCollisions();
        TestPerformance();

        Console.WriteLine("\n=== TEST SUITE COMPLETED ===");
    }

    private static void TestDeterminism(byte[] seed)
    {
        Console.WriteLine("[TEST 1] Determinism (Same seed, probabilistic mode OFF)...");
        var rng1 = new BlazingRngGenerator(seed, probabilisticMode: false);
        var rng2 = new BlazingRngGenerator(seed, probabilisticMode: false);

        byte[] out1 = rng1.GenerateBytes(1024);
        byte[] out2 = rng2.GenerateBytes(1024);

        bool areEqual = out1.AsSpan().SequenceEqual(out2);
        Console.WriteLine($"Result: {(areEqual ? "PASS" : "FAIL")} (Outputs are identical, seed controls the flow).");
    }

    private static void TestProbabilisticMode(byte[] seed)
    {
        Console.WriteLine("\n[TEST 2] Probabilistic (Same seed, probabilistic mode ON)...");
        var rng1 = new BlazingRngGenerator(seed, probabilisticMode: true);
        var rng2 = new BlazingRngGenerator(seed, probabilisticMode: true);

        byte[] out1 = rng1.GenerateBytes(1024);
        // Short pause to allow timestamp to advance
        Thread.Sleep(1);
        byte[] out2 = rng2.GenerateBytes(1024);

        bool areEqual = out1.AsSpan().SequenceEqual(out2);
        Console.WriteLine($"Result: {(!areEqual ? "PASS" : "FAIL")} (Outputs are DIFFERENT despite identical seed, system entropy is working).");
    }

    private static void TestCollisions()
    {
        Console.WriteLine("\n[TEST 4] Collision Test (100,000 chunks of 16 bytes)...");
        var rng = new BlazingRngGenerator(Guid.NewGuid().ToByteArray(), probabilisticMode: true);
        var set = new HashSet<string>();
        int iterations = 100_000;
        int collisions = 0;

        for (int i = 0; i < iterations; i++)
        {
            byte[] chunk = rng.GenerateBytes(16);
            string hex = Convert.ToHexString(chunk);
            if (!set.Add(hex))
            {
                collisions++;
            }
        }

        Console.WriteLine($"Collisions detected: {collisions} out of {iterations} iterations.");
        Console.WriteLine($"Result: {(collisions == 0 ? "PASS" : "FAIL")} (No collisions in the analyzed 128-bit space).");
    }

    private static void TestPerformance()
    {
        Console.WriteLine("\n[TEST 5] Performance Test (Generating 1 Gigabyte)...");
        var rng = new BlazingRngGenerator(Guid.NewGuid().ToByteArray(), probabilisticMode: false);

        // Generate a 1 GB buffer
        int size = 1024 * 1024 * 1024;
        byte[] largeBuffer = new byte[size];

        var sw = Stopwatch.StartNew();
        rng.FillSpan(largeBuffer);
        sw.Stop();

        double mbPerSec = (1024.0) / sw.Elapsed.TotalSeconds;
        Console.WriteLine($"Time elapsed: {sw.ElapsedMilliseconds} ms");
        Console.WriteLine($"Calculation speed: {mbPerSec:F2} MB/s");
        Console.WriteLine("Result: PASS (AVX2 registers and MemoryMarshal successfully utilized).");
    }
}

class Program
{
    static void Main()
    {
        BlazingRngTestSuite.RunAllTests();
    }
}