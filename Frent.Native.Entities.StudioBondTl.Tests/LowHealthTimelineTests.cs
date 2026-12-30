using System.Collections.Generic;
using System.Text;
using Bond;
using Bond.Lego;
using Bond.Unity.Timeline;
using LegoPackSv;
using NUnit.Framework;
using Sv.Bond;
using Sv.Host;
using Tl;
namespace Frent.StudioBondEcs.Tests
{
    public sealed unsafe class LowHealthTimelineTests
    {
        sealed class EcsBridge : IHostBridge
        {
            readonly BondTlWorld world;
            public EcsBridge(BondTlWorld world) => this.world = world;
            public string Name => "tl.unity";
            public bool Takes(byte kind) => BondPorts.IsTl(kind);
            public void Handle(ref BondOp op, uint target) => world.Handle(ref op, target);
            public void CaptureSnapshot(uint frame) => world.CaptureSnapshot(frame);
            public void Step(uint frame, float deltaTime, List<Edge> edges) => world.Step(edges);
            public bool CanRestore(uint frame) => world.CanRestore(frame);
            public bool RestoreSnapshot(uint frame) => world.RestoreSnapshot(frame);
            public void Dispose() => world.Dispose();
        }
        [Test]
        public void SvLowHealthEntryRunsNamedFrentTimelineOnlyForAffectedUnit()
        {
            using var tables = new BondGeneratedTables(); GeneratedRuleNames names = default;
            ushort Verb(string name) { Assert.That(names.Find(NameKind.Verb, Encoding.UTF8.GetBytes(name), out uint id), Is.True, name); return checked((ushort)id); }
            using var loop = new FrameLoop<HostKernels>(PackData.Create(), new HostOptions { EntityCapacity = 64, Workers = 1, FramesPerEpoch = 1 });
            int unit = loop.Spawn((int)Template.dummy), other = loop.Spawn((int)Template.dummy); uint slot = (uint)unit, otherSlot = (uint)other;
            Assert.That(loop.World.Write(unit, (ushort)Intrinsic.Shield, 20), Is.True);
            byte[] library = LibraryAssembler.Assemble(new[] { new LibraryPart { Name = "IntroClip", Tlb = BondTlWorld.BuildMinimalTlb(12, loop: false) } }, 60u, LibrarySettings.Default);
            using var tl = new BondTlWorld(new[] { unit, other }, snapshotWindow: 64, customLibraryBytes: library);
            BondConfig config = BondConfig.Default; config.InputDelay = 0; var bond = BondLoop.Create(config, tables.Tables);
            try
            {
                using var driver = new BondDriver<HostKernels, NoHostOpHandler>(bond, loop); driver.AddBridge(new EcsBridge(tl));
                BondContext ctx = BondContext.Empty(0); ctx.Speaker = otherSlot; ctx.Target = slot;
                TextResult parsed = RuleText.Parse(Encoding.UTF8.GetBytes("WHEN event LowHealth starts THEN play_tl IntroClip"), ref names, out ReactorDef def);
                Assert.That(parsed.Ok, Is.True, parsed.Error + " at " + parsed.Position); int id = bond.DefineReactor(ref def); Assert.That(id, Is.GreaterThanOrEqualTo(0));
                var arm = new BondCommand { Verb = Verb("arm_reactor"), Who = Who.None, Presence = Bond.Has.Arg0, Arg0 = (uint)id }; Assert.That(bond.Admit(ref arm, ref ctx, 0, 10000, 0).Verdict, Is.EqualTo(Verdict.Accepted));
                int starts = 0, ends = 0, enters = 0, leaves = 0;
                void Tick(int frames)
                {
                    for (int i = 0; i < frames; i++)
                    {
                        driver.Tick();
                        foreach (Edge edge in driver.ObservedEdges)
                        {
                            if (edge.Kind == EdgeKind.ClipStart || edge.Kind == EdgeKind.ClipEnd) { Assert.That(edge.Slot, Is.EqualTo(slot)); Assert.That(edge.Id, Is.EqualTo((ushort)1)); if (edge.Kind == EdgeKind.ClipStart) starts++; else ends++; }
                            if (edge.Slot != slot || edge.Id != (ushort)global::LegoPackSv.Event.LowHealth) continue;
                            if (edge.Kind == EdgeKind.EventEnter) enters++; if (edge.Kind == EdgeKind.EventLeave) leaves++;
                        }
                    }
                }
                void Say(string verb, int amount, int frames = 3) { var cmd = new BondCommand { Verb = Verb(verb), Who = Who.MyTarget, Amount = amount, Presence = Bond.Has.Amount }; Assert.That(bond.Admit(ref cmd, ref ctx, 0, 10000, (uint)loop.Frame).Verdict, Is.EqualTo(Verdict.Accepted)); Tick(frames); }
                int Health() => loop.Read(unit, (int)Intrinsic.Health); bool Low() => loop.Level(unit, (ushort)global::LegoPackSv.Event.LowHealth);
                Tick(2); Say("hit",10); Assert.That(Health(), Is.EqualTo(100)); Assert.That(loop.Read(unit,(int)Intrinsic.Shield), Is.EqualTo(10)); Assert.That(starts, Is.Zero);
                Say("hit",80); Assert.That(Health(), Is.EqualTo(30)); Assert.That(Low(),Is.False); Assert.That((enters,starts),Is.EqualTo((0,0)));
                Say("hit",1); Assert.That(Health(),Is.EqualTo(29)); Assert.That(Low(),Is.True); Assert.That((enters,starts),Is.EqualTo((1,1))); Assert.That(tl.IsPlaying(slot,1),Is.True); Assert.That(tl.TickOf(slot,1),Is.GreaterThan(0));
                Assert.That(tl.SlotToEntity.TryGetValue(slot, out var entity), Is.True);
                var realPlayback = tl.EcsWorld.EntityManager.GetBuffer<global::Tl.Unity.Playback>(entity, true);
                bool found = false;
                for (int n = 0; n < realPlayback.Length; n++)
                    if (realPlayback[n].Timeline == 1 && (realPlayback[n].Flags & (PlaybackFlags.Stopping | PlaybackFlags.Ended)) == 0) found = true;
                Assert.That(found, Is.True, "the reaction occupies a real Frent ECS Playback buffer");

                long fires=bond.Stats.Fires; Say("hit",9,20); Assert.That(Health(),Is.EqualTo(20)); Assert.That(Low(),Is.True); Assert.That((enters,starts,ends),Is.EqualTo((1,1,1))); Assert.That(bond.Stats.Fires,Is.EqualTo(fires)); Assert.That(tl.PlayingCount(slot),Is.Zero);
                Say("heal",19); Assert.That(Health(),Is.EqualTo(39)); Assert.That(Low(),Is.True); Assert.That(leaves,Is.Zero);
                Say("heal",1); Assert.That(Health(),Is.EqualTo(40)); Assert.That(Low(),Is.False); Assert.That(leaves,Is.EqualTo(1));
                uint before=(uint)loop.Frame; Say("hit",11); Assert.That(Health(),Is.EqualTo(29)); Assert.That(Low(),Is.True); Assert.That((enters,starts),Is.EqualTo((2,2))); Assert.That(tl.IsPlaying(slot,1),Is.True); Assert.That(loop.Read(other,(int)Intrinsic.Health),Is.EqualTo(100)); Assert.That(tl.PlayingCount(otherSlot),Is.Zero);
                uint end=(uint)loop.Frame; ulong digest=loop.LastDigest; ulong state=bond.StateHash(); string playback=tl.PlayingSummary(slot)+"|"+tl.PlayingSummary(otherSlot);
                Assert.That(driver.TryGoBack(before,out uint back),Is.True,driver.RefusedBy); Assert.That(back,Is.EqualTo(before));
                Assert.That(Health(),Is.EqualTo(40)); Assert.That(Low(),Is.False);
                Assert.That(tl.PlayingCount(slot),Is.Zero); Assert.That(tl.PlayingCount(otherSlot),Is.Zero);
                Assert.That(loop.Read(other,(int)Intrinsic.Health),Is.EqualTo(100));
                starts=enters=ends=leaves=0; Tick((int)(end-before));
                Assert.That((enters,starts,ends,leaves),Is.EqualTo((1,1,0,0)));
                Assert.That(Health(),Is.EqualTo(29)); Assert.That(Low(),Is.True);
                Assert.That(tl.IsPlaying(slot,1),Is.True); Assert.That(tl.PlayingCount(otherSlot),Is.Zero);
                Assert.That(loop.Read(other,(int)Intrinsic.Health),Is.EqualTo(100));
                Assert.That(loop.LastDigest,Is.EqualTo(digest)); Assert.That(bond.StateHash(),Is.EqualTo(state));
                Assert.That(tl.PlayingSummary(slot)+"|"+tl.PlayingSummary(otherSlot),Is.EqualTo(playback));
            }
            finally { bond.Dispose(); }
        }
    }
}
