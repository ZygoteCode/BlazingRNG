using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace BlazingRng;

/// <summary>
/// Ultra-high performance Random Byte Generator based on AVX2 and Entropy Injection.
/// </summary>
public unsafe class BlazingRngGenerator
{
    private Vector256<uint> _stateA;
    private Vector256<uint> _stateB;
    private readonly bool _probabilisticMode;

    /// <summary>
    /// Initializes the generator with an arbitrary size seed.
    /// </summary>
    /// <param name="seed">Byte array for initialization.</param>
    /// <param name="probabilisticMode">If true, injects real-time system entropy making output unpredictable even with the same seed.</param>
    public BlazingRngGenerator(byte[] seed, bool probabilisticMode = true)
    {
        if (!Avx2.IsSupported)
            throw new NotSupportedException("The current architecture does not support AVX2, which is essential for this algorithm.");

        _probabilisticMode = probabilisticMode;
        InitializeState(seed);
    }

    /// <summary>
    /// Absorbs the seed into the 512-bit state.
    /// </summary>
    private void InitializeState(byte[] seed)
    {
        // Initialization with arbitrary constants (Golden Ratio and Pi) to break symmetry
        uint[] initA = { 0x9e3779b9, 0x243f6a88, 0xb7e15162, 0xc081ce6e, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070 };
        uint[] initB = { 0x19c46d4a, 0x29b1523c, 0xc382b6fc, 0xdae2ce2d, 0x7a6ab8a7, 0x9320b924, 0xbf0a996b, 0xe46313fa };

        fixed (uint* pA = initA, pB = initB)
        {
            _stateA = Avx.LoadVector256(pA);
            _stateB = Avx.LoadVector256(pB);
        }

        // If seed is empty, inject initial temporal entropy
        if (seed == null || seed.Length == 0)
        {
            seed = BitConverter.GetBytes(Stopwatch.GetTimestamp());
        }

        // Seed absorption (Sponge-like construction via AVX2)
        int cursor = 0;
        while (cursor < seed.Length)
        {
            uint[] tempBlock = new uint[8];
            for (int i = 0; i < 8 && cursor < seed.Length; i++)
            {
                int bytesToRead = Math.Min(4, seed.Length - cursor);
                uint val = 0;
                for (int j = 0; j < bytesToRead; j++)
                {
                    val |= (uint)seed[cursor++] << (j * 8);
                }
                tempBlock[i] = val;
            }

            fixed (uint* pTemp = tempBlock)
            {
                Vector256<uint> seedVector = Avx.LoadVector256(pTemp);
                // Deep mixing
                _stateA = Avx2.Xor(_stateA, seedVector);
                MixState();
            }
        }

        // Warm-up cycles to eliminate initial bias
        for (int i = 0; i < 16; i++) MixState();
    }

    /// <summary>
    /// Core chaotic permutation function on 512 bits via AVX2.
    /// Uses Shift, Xor, and Add operations to simulate non-linear behavior.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void MixState()
    {
        // Simulation of a 32-bit left rotation (AVX2 lacks native vprold found in AVX512)
        // Rotate stateA by 11
        Vector256<uint> shiftLeftA = Avx2.ShiftLeftLogical(_stateA, 11);
        Vector256<uint> shiftRightA = Avx2.ShiftRightLogical(_stateA, 32 - 11);
        Vector256<uint> rotA = Avx2.Or(shiftLeftA, shiftRightA);

        // Xor and Add for bit diffusion
        _stateA = Avx2.Add(rotA, _stateB);
        _stateB = Avx2.Xor(_stateB, rotA);

        // Shuffle to mix words (Breaking vertical vector lanes)
        // Permute2x128 instruction mixes 128-bit lanes
        _stateA = Avx2.Permute2x128(_stateA, _stateA, 0x01);
        _stateB = Avx2.Shuffle(_stateB, 0x4E); // 01001110 in binary
    }

    /// <summary>
    /// Generates a specific amount of random bytes at ultra-high speed.
    /// </summary>
    /// <param name="outputSize">Number of bytes to generate.</param>
    /// <returns>Byte array containing the result.</returns>
    public byte[] GenerateBytes(int outputSize)
    {
        byte[] output = new byte[outputSize];
        FillSpan(output);
        return output;
    }

    /// <summary>
    /// Fills an existing buffer. Zero-allocation, maximum performance.
    /// </summary>
    public void FillSpan(Span<byte> buffer)
    {
        int cursor = 0;
        int length = buffer.Length;

        // Temporary vector to extract fast environmental entropy
        Vector256<uint> environmentalNoise = Vector256<uint>.Zero;

        fixed (byte* pBuffer = buffer)
        {
            while (cursor < length)
            {
                if (_probabilisticMode)
                {
                    // Ultra-fast entropy injection (Non-blocking)
                    long ticks = Stopwatch.GetTimestamp();
                    long allocations = GC.GetTotalAllocatedBytes();
                    int threadId = Environment.CurrentManagedThreadId;

                    // Create hardware-induced noise without calling slow OS APIs
                    uint noiseVal1 = (uint)(ticks ^ (ticks >> 32));
                    uint noiseVal2 = (uint)(allocations ^ (allocations >> 32)) ^ (uint)threadId;

                    uint* pNoise = stackalloc uint[8] { noiseVal1, noiseVal2, noiseVal1, noiseVal2, noiseVal1, noiseVal2, noiseVal1, noiseVal2 };
                    environmentalNoise = Avx.LoadVector256(pNoise);

                    _stateA = Avx2.Xor(_stateA, environmentalNoise);
                }

                MixState();

                // Final state combination for output (32 bytes per iteration)
                Vector256<uint> outputVector = Avx2.Add(_stateA, _stateB);

                int remainingBytes = length - cursor;
                if (remainingBytes >= 32)
                {
                    // Ultra-high speed aligned write
                    Avx.Store((uint*)(pBuffer + cursor), outputVector);
                    cursor += 32;
                }
                else
                {
                    // Write remaining bytes if not a multiple of 32
                    uint* pTemp = stackalloc uint[8];
                    Avx.Store(pTemp, outputVector);
                    byte* pTempBytes = (byte*)pTemp;

                    for (int i = 0; i < remainingBytes; i++)
                    {
                        pBuffer[cursor++] = pTempBytes[i];
                    }
                }
            }
        }
    }
}