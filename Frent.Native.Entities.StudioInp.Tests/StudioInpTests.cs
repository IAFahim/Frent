using System.Runtime.InteropServices;
using Inp;
using NUnit.Framework;

namespace StudioInpTests;

public unsafe class InputGameplayTests
{
    private static InputEvent Button(ushort seat, uint generation, bool pressed)
        => new() { Seat = seat, Generation = generation, Value = Sample.Button(0, pressed) };

    private static void CheckSignal(Signal signal, int route, ushort seat, uint generation, uint target,
        uint targetGeneration, uint id, Outcome outcome, int argument, Phase phase)
    {
        Assert.That(signal.Route, Is.EqualTo(route));
        Assert.That(signal.Seat, Is.EqualTo(seat));
        Assert.That(signal.Generation, Is.EqualTo(generation));
        Assert.That(signal.Target, Is.EqualTo(target));
        Assert.That(signal.TargetGeneration, Is.EqualTo(targetGeneration));
        Assert.That(signal.Id, Is.EqualTo(id));
        Assert.That(signal.Outcome, Is.EqualTo(outcome));
        Assert.That(signal.Argument, Is.EqualTo(argument));
        Assert.That(signal.Value.Phase, Is.EqualTo(phase));
    }

    [Test]
    public void LinkedCoreRoutesPressAndReleaseToOwningActors()
    {
        Assert.That(typeof(World).Assembly.GetName().Name, Is.EqualTo("StudioInp"));
        Config config = new()
        {
            Seats = 2, Routes = 2, Actions = 4, History = 32, HistoryTicks = 16, Rules = 4, Signals = 8
        };
        long bytes = World.Bytes(config);
        Assert.That(bytes, Is.GreaterThan(0));
        void* memory = NativeMemory.Alloc((nuint)bytes);
        Assert.That(memory != null, Is.True);
        try
        {
            Assert.That(World.TryCreate(memory, bytes, config, 0, out World world), Is.True);
            Assert.That(world.Join(0, 1), Is.True);
            Assert.That(world.Join(1, 2), Is.True);
            Assert.That(world.Bind(0, 0, 1, 101, 7), Is.True);
            Assert.That(world.Bind(1, 1, 2, 202, 8), Is.True);

            Rule* rules = stackalloc Rule[]
            {
                new() { Route = -1, Slot = 0, Id = 11, StepCount = 1, Fire = Fire.EachMatch, Outcome = Outcome.Move, Argument = 2 },
                new() { Route = -1, Slot = 1, Id = 12, FirstStep = 1, StepCount = 1, Fire = Fire.EachMatch, Outcome = Outcome.Play, Argument = 7 }
            };
            Step* steps = stackalloc Step[] { Step.Press(0), Step.Release(0) };
            InputEvent* input = stackalloc InputEvent[2];
            Frame frame = new() { Inputs = input, Rules = rules, RuleCount = 2, Steps = steps, StepCount = 2 };

            frame.InputCount = 1;
            input[0] = Button(0, 1, true);
            Assert.That(world.Advance(frame), Is.EqualTo(Status.Ok));
            Assert.That(world.SignalCount, Is.EqualTo(1));
            CheckSignal(world.Signals[0], 0, 0, 1, 101, 7, 11, Outcome.Move, 2, Phase.Down);

            frame.InputCount = 2;
            input[0] = Button(0, 1, false);
            input[1] = Button(1, 2, true);
            Assert.That(world.Advance(frame), Is.EqualTo(Status.Ok));
            Assert.That(world.SignalCount, Is.EqualTo(2));
            Signal first = world.Signals[0], second = world.Signals[1];
            if (first.Target == 202) (first, second) = (second, first);
            CheckSignal(first, 0, 0, 1, 101, 7, 12, Outcome.Play, 7, Phase.Up);
            CheckSignal(second, 1, 1, 2, 202, 8, 11, Outcome.Move, 2, Phase.Down);

            frame.InputCount = 0;
            Assert.That(world.Advance(frame), Is.EqualTo(Status.Ok));
            Assert.That(world.SignalCount, Is.Zero);

            frame.InputCount = 1;
            input[0] = Button(1, 2, false);
            Assert.That(world.Advance(frame), Is.EqualTo(Status.Ok));
            Assert.That(world.SignalCount, Is.EqualTo(1));
            CheckSignal(world.Signals[0], 1, 1, 2, 202, 8, 12, Outcome.Play, 7, Phase.Up);
            Assert.That(world.Tick, Is.EqualTo(4));
        }
        finally
        {
            NativeMemory.Free(memory);
        }
    }
}
