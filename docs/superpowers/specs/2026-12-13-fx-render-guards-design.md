# FX Render Guards and Diagnostics

**Status:** Design approved in chat, including the shared-assembly refinement  
**Date:** 2026-12-13

## Context

A supplied gameplay recording shows intermittent, sharp-edged white and dark
polygons across the 3D world while the HUD and first-person weapon remain
visible. This points to malformed or excessively large world-rendered geometry,
but does not establish a root cause. A previous 50v50 stress run recorded one
Unity `Ran out of Graphics Ring Buffer space` warning, while the existing
particle probe reported no non-finite particles. That probe does not cover
tracer endpoints or every vegetation instance matrix, and the warning was not
timestamped against the visual artifact.

The change should improve evidence and prevent invalid or unbounded dynamic
render data from reaching Unity without suppressing ordinary effects or
presuming that the ring-buffer warning caused the artifact.

## Goals

- Record render-boundary anomalies with enough timing information to compare
  them with a captured frame.
- Reject invalid tracer, Stretch-particle, and vegetation-instance data before
  it is submitted to a renderer.
- Preserve normal visual output and gameplay behavior.
- Re-run a controlled stress scenario before and after the guards.

## Non-goals

- Do not tune or disable Bloom, fog, flashbangs, or normal FX intensity.
- Do not change the default graphics ring-buffer size or hide Unity warnings.
- Do not claim the ring-buffer warning is causal without time-correlated
  evidence.
- Do not change the frozen web client or server behavior.

## Selected approach

Three approaches were considered:

1. Reduce or disable effects globally. This could hide the symptom while
   changing gameplay presentation and would not identify malformed geometry.
2. Increase the ring buffer by default. This could mask resource pressure and
   does not address invalid endpoints or instance transforms.
3. Instrument and guard the data at the rendering boundaries. This retains
   normal effects, provides evidence for the next diagnosis, and is the selected
   approach.

## Design

### Diagnostics

Extend the existing FX diagnostics rather than adding a second monitoring
system:

- Put the shared render-boundary validators and rejection counters in a small,
  dependency-free `TenTides.FxGuards` runtime assembly. `FxDiagnostics`,
  `Map`, `Weapons`, `AirView`, `VehiclesView`, `AtmosphereView`, and
  `WreckSmoke` may reference it; it must not reference any of them. This avoids
  an asmdef cycle because the existing diagnostics assembly already depends on
  higher-level render assemblies.
- Record Unity realtime seconds and frame number when a ring-buffer warning is
  received. Keep only a bounded recent history so a long match cannot grow
  memory without limit.
- Track invalid/rejected data by source category: weapon, air, vehicle, and
  naval tracers; Stretch particles; and vegetation instances. Expose counters
  and peak valid values in the existing probe summary, and keep a bounded
  recent history with realtime seconds and frame numbers for rejected inputs.
- Count at data submission points instead of searching the full scene every
  frame. Retain the existing particle sampling approach for particle size and
  finite-value statistics.
- Keep Unity's original warning visible. Diagnostic recording must not swallow
  or downgrade it.

### Guarded render inputs

- **Tracers:** Validate origin, end, speed, width, and time before activating a
  pooled `LineRenderer`; validate computed head/tail positions before updating
  it. Include naval tracers, validating their direction and range-derived
  endpoints as well. Reject non-finite values and values outside conservative
  bounds: world coordinates and tracer length up to 10 km, speed up to
  10,000 m/s, and width up to 20 m. These ceilings are far above the
  authoritative weapon/naval ranges and normal tracer widths, but prevent
  pathological submissions. Rejection leaves the slot inactive and increments
  the source counter.
- **Stretch particles:** Validate emitted positions, velocities, and sizes at
  the pool emission boundary. Reject non-finite or out-of-domain emissions
  before they enter the particle system. Also validate live, Unity-emitted rain
  particles before the existing `SetParticles` submission, expiring invalid
  entries through that existing buffer rather than introducing a scene scan.
  The existing 20 m particle-size ceiling remains authoritative; cap
  Stretch-particle lifetimes at a generous 60 seconds to prevent malformed
  values from retaining particles indefinitely. Keep existing particle size
  diagnostics and report rejected particles separately.
- **Vegetation instances:** Validate each instance transform before including
  its matrix in an instanced draw batch. Reject non-finite values, world
  positions outside the 10 km safety envelope, non-affine matrices, and
  transformed mesh bounds with extents above 250 m (the existing FX diagnostics
  classify bounds above this scale as huge). Skip invalid instances and count
  them; do not submit a malformed matrix.

Use the authoritative gameplay/world limits already present in the relevant
data contracts and map/content definitions. Where a rendering input currently
has no explicit finite bound, establish a documented bound from those
authoritative limits and cover it in tests; do not introduce arbitrary runtime
settings or silently clamp malformed values into plausible-looking data.

Follow the Unity codebase convention for hub classes: put focused logic in
topic-specific partial files and keep hub edits limited to the required hooks.
Reuse existing FX diagnostics and test organization. Add only the necessary
references to the independent guard assembly and verify there is no dependency
cycle.

### Runtime comparison

1. Verify the default Unity ring-buffer setting and the supported command-line
   syntax before choosing any alternate value.
2. Capture a baseline run on the same map, weather/time, camera orientation,
   player setup, and 50v50 stress conditions. Record probe output, Unity
   warnings, and video with timestamps.
3. Run the same scenario after the guards. Compare visual artifacts, rejected
   input counters, particle/vegetation peaks, and timestamped ring-buffer
   warnings.
4. If the baseline can be reproduced reliably, perform a separate controlled
   comparison with an explicitly chosen ring-buffer size. Keep this as a
   diagnostic experiment only; do not persist it as a project default.

If Unity, the local server, or the test harness prevents a comparable run, report
the exact blocker and available logs. Do not treat an incomplete run as evidence
that the issue is fixed.

## Testing

- Add focused Unity EditMode tests for finite valid inputs, NaN/Infinity,
  out-of-domain finite values, and the rejection/counter behavior at each
  boundary.
- Verify that ordinary in-domain values continue through existing pools and
  vegetation batching without being rejected.
- Run the repository's required Unity Core and EditMode checks, TS typecheck
  and tests, localization validation, and other applicable project gates.
- Complete and compare the controlled runtime stress runs when the Unity
  editor/server harness is available. Report all remaining ring-buffer
  warnings; never suppress or skip a failing test to obtain a green result.

## Acceptance criteria

- Invalid and out-of-domain render inputs are not submitted to Unity renderers.
- Normal in-domain FX and vegetation retain their existing behavior.
- Probe output identifies anomaly category and timing, and ring-buffer warnings
  remain visible with a timestamp/frame reference.
- Focused tests cover rejection and preservation of valid inputs.
- Runtime comparison is reported honestly, including any unresolved visual
  artifact, warning, or harness limitation.

## Risks and mitigations

- **Overly restrictive bounds could suppress legitimate FX.** Derive limits
  from authoritative gameplay and map data, and test valid edge-of-domain
  inputs.
- **Instrumentation could add frame cost.** Update counters at existing
  submission points and avoid global per-frame renderer searches.
- **A guard could hide the original upstream defect.** Count and report every
  rejection by category; do not silently substitute fallback geometry.
- **Ring-buffer warnings may be unrelated.** Preserve them and correlate their
  timestamps with the recorded artifact rather than treating the count alone as
  proof.
