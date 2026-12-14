# Changelog

All notable changes to this package are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.1.0-preview.1] - 2026-12-14

### Added

- `ViewForEachJob<TJob, T1..T3>`, `ViewForEachWithEntityJob<TJob, T1..T3>` and the `ScheduleForEach` /
  `ScheduleForEachWithEntity` extensions over Frent's `NativeQueryView`.
- `ArchetypeViewJobParallel<TJob>` and the `ScheduleArchetypes` / `RunArchetypesBurst` extensions: an
  `INativeArchetypeJob` once per archetype, as an `IJobParallelFor`.
- `ArchetypeViewJob<TJob>` and the `ScheduleArchetypesSingleThreaded` / `RunArchetypesSingleThreaded` extensions: the
  same job over every archetype in order as one `IJob`, with one copy of the job struct (copied back by the `Run` form).
- EditMode tests.
