using Frent.Fuzzing;
using Frent.Fuzzing.Runner;

if (args.Length == 0)
{
    Fuzzer.CreateFuzzProcesses();
}
else
{
    InconsistencyException? e = WorldState.Fuzz(args, true, out int seed);

    if (e is not null)
    {
        Console.Error.WriteLine(e.Message);
        return 1;
    }
    else
    {
        Console.WriteLine($"Seed {seed} passed");
    }
}

return 0;
