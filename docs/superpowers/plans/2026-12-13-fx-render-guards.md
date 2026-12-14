# FX Render Guards Implementation Plan

## 1. Add the independent guard assembly

- Add `TenTides.FxGuards`, a small Unity runtime assembly with no dependencies,
  for finite-value checks and rejection counters for weapon, air, vehicle, and
  naval tracer inputs, Stretch-particle emissions/live rain particles, and
  vegetation matrices.
- Add only required references from renderers and diagnostics; verify the
  assembly graph remains acyclic.
- Reuse the existing 20 m particle-size ceiling for Stretch-particle geometry.
- Reject malformed values rather than clamping them; keep valid inputs
  unchanged.
- Add focused EditMode tests for finite, NaN/Infinity, oversized, and ordinary
  accepted values.

## 2. Guard tracer spawn and update

- Add pre-allocation validation and source-specific counters to weapon, air,
  vehicle, and naval tracer paths.
- Validate calculated line endpoints during pool updates; deactivate a slot
  and count rejection if its data becomes invalid.
- Add regression tests proving invalid tracers never activate while current
  in-range tracer cases still work.

## 3. Guard Stretch-particle emission and vegetation batches

- Route Stretch-particle emissions through the shared validator in weapon
  muzzle, weapon, air, vehicle, and combat FX emitters; validate live rain
  particles at their existing `SetParticles` submission. Leave billboard and
  mesh-particle behavior untouched.
- Validate every vegetation instance matrix before adding it to a render batch,
  reject invalid matrices, and preserve the existing batch ordering for valid
  matrices.
- Add focused tests for invalid Stretch emissions and matrix rejection, plus
  existing valid-pool/vegetation regressions.

## 4. Improve probe timing and summary

- Store a bounded history of ring-buffer warning elapsed-time/frame records.
- Store a bounded realtime/frame history of rejected render inputs.
- Include rejection counts and recent events by source in the existing FX
  probe summary without suppressing Unity warnings.
- Add tests for warning timestamps/history bounds and summary counters.

## 5. Verify behavior and run project gates

- Run the focused Unity EditMode tests, then the required Unity Core and
  EditMode checks, TS typecheck/tests, localization validation, and applicable
  project checks.
- Run a same-conditions 50v50 baseline/post-change comparison if the editor and
  local server harness are available; record video, probe output, and remaining
  warnings.
- Verify ring-buffer default/argument semantics before any separate controlled
  size comparison. Do not change project defaults or suppress failures.
