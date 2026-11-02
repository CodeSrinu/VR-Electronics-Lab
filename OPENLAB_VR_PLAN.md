# OpenLab VR: Master Implementation Plan

**Project:** VR Electronics Laboratory (Unity, Built-in RP, XR Interaction Toolkit, Meta Quest 3/3S)
**Goal of this document:** Give an AI coding assistant everything it needs to upgrade the circuit simulation into a realistic, stable, extensible sandbox, one gated phase at a time.
**Owner:** Srinu. He reviews every change. Nothing is merged unless he can explain it.

---

## 0. How to use this document (read first, AI)

1. You are given **one phase at a time**. Do not start the next phase, and do not "improve" unrelated code.
2. Before writing code, reply with: (a) your understanding of the phase, (b) the files you will touch, (c) your approach in plain language, (d) risks. **Wait for approval.**
3. After approval, implement. Then show: files changed, why, and which acceptance tests now pass.
4. A phase is **done only when its acceptance tests are green**. "Looks right" is not done.
5. If something in this plan conflicts with the existing code, **stop and ask**. Do not silently pick a side.
6. Explain concepts briefly alongside code. The owner wants to understand the architecture, not just receive code.

---

## 1. Current state and target

The solver already has: full MNA (conductance matrix, Gaussian elimination, per-component `Stamp()`), BFS validation (`IsCircuitValid` / `HasCompletePath`), breadboard node logic with one-hole-one-leg constraints.

### Known problems (verified)
- Components are one-shot stampers. After solving, nothing feeds results back, so state (blown, charge, heat) never changes the circuit.
- A "blown" LED is visual only. It still conducts, so series circuits stay lit.
- Battery has no internal resistance, so shorts produce unbounded current.
- Resistor has no power rating, so it cannot fail.
- LED is linear/threshold, not exponential.
- Capacitor is basic (no failure, no polarity, no visual feedback).

### Owner-reported bugs (user-visible, must become failing tests in Phase 0)

| ID | Reported symptom | Expected real-world behavior |
|---|---|---|
| B1 | **Power rails (breadboard) are not working properly.** | Every hole in one rail strip is electrically the same node. A component or wire in any hole of the rail connects to the supply on that rail. |
| B2 | **LEDs in series or parallel: the first one blows and the second one keeps glowing.** | **Series:** when the first LED blows (open), the loop is broken, so the second LED goes dark immediately. **Parallel:** the second LED may keep glowing (that is correct) but its current must rise or stay consistent with the new circuit, and it must not keep glowing by *ignoring* the blown one's state in a series path. |
| B3 | A blown component still conducts (same root cause as B2: failure is visual only). | Blown means open circuit (`G_OPEN`), latched. |
| B4 | Battery has no internal resistance, so shorts give unbounded current. | Finite current limited by internal resistance. |
| B5 | Resistor cannot fail (no power rating). | Overload accumulates heat, then blows, latched. |

> **Unknowns the AI must resolve in Phase 0 (do not guess):**
> - **B1:** exactly *how* the rails fail is not yet characterized. Reproduce it first. Check, in this order: (1) are all holes of one rail strip mapped to **one** node key, or is the rail split into several nodes (for example per hole, per half, or per section)? (2) does the one-hole-one-leg Dictionary logic treat rail holes differently from the main grid? (3) are `+` and `-` rails ever accidentally merged or swapped (for example mixed-up top/bottom naming)? (4) does `HasCompletePath` / BFS validation traverse rail connections the same way the solver does, or can the validator and the solver disagree? Report which one it is with evidence (printed node IDs), then fix.
> - **B2:** confirm whether the "blown" flag is read by the solver at all. Expected finding: the solver never sees it (visual only), which is the framework gap Phases 1 to 3 fix. Do not patch it with a special case in the LED script. Fix it through the component contract and latching failure (R4, R5).
> - If the owner can reproduce B1 or B2 in a specific layout, add that exact layout as a regression test fixture.

### Target (definition of "complete sandbox")
The user can freely connect, for example, **3 batteries in series, N resistors, and 5 bulbs** (series, parallel, mixed) and the result matches real-world physics. Components that exceed their ratings fail and the failure changes the circuit. The simulation never produces NaN or Infinity, and it runs within the frame budget on Quest.

---

## 2. Hard rules (non-negotiable)

### R1. Netlist is the single source of truth
- The circuit exists as data: nodes, components, terminals, connections.
- Scene objects (breadboard holes, VR prefabs) **build and display** the netlist. They never are the netlist.
- The solver reads **only** the netlist. It must not reference `Transform`, `GameObject`, or XR types.
- This is required so the future guided/learning mode, validators, and troubleshooters can query the circuit.

### R2. Stamp purity
- `Stamp()` is a **pure function** of (component parameters, internal state, last iteration's voltages).
- No side effects in `Stamp()`: no state mutation, no events, no logging in the hot path, no allocation.
- `Stamp()` may be called many times per solve (Newton-Raphson iterations).

### R3. State changes happen only in `UpdateState()`
- Called **once per accepted solve step**, after convergence, never inside the NR loop.
- All physical state (capacitor charge, accumulated heat, blown flag) changes here and only here.

### R4. Failure is latching
- Once a component is blown, it stays blown until the user explicitly replaces/resets it.
- A blown component changes its stamp (see R5). The solver itself has no special failure code path.
- Re-solve after any failure transition, with a bounded outer loop (cap 5 re-solves per step).

### R5. Never use true infinity or true zero
| Real concept | Model as |
|---|---|
| Open circuit | Conductance `G_OPEN = 1e-12 S` (not infinite resistance) |
| Short circuit / wire | Resistance `R_WIRE = 1e-3 Ω` (not zero) |
| Every node's path to ground | `GMIN = 1e-12 S` from every node to ground |
| Battery | Ideal source **plus** series internal resistance (default 0.1 Ω, per-type configurable) |

Constants live in one `SimConstants` file. No magic numbers elsewhere.

### R6. Numerical safety
- Gaussian elimination **with partial pivoting**.
- Detect singular/near-singular pivots (`|pivot| < 1e-18`): handle gracefully (fall back to last good solution), never divide by it.
- After every solve, check the solution vector with `float.IsNaN/IsInfinity` (or double equivalents). On failure: **discard the result, keep the last good state, report a solver fault event.** Never write NaN into component state.
- Use `double` for the solver math. Convert to `float` only for display.
- Exponentials (diodes) must be clamped or voltage-step limited. No raw `exp()` of an unbounded argument.

### R7. Fixed simulation timestep
- The solver advances in **fixed steps** (`SIM_DT`, default 1 ms) independent of frame rate, via an accumulator.
- Cap steps per frame (e.g., 8) to avoid a death spiral. Excess time is dropped, not queued.
- Optional global `SimTimeScale` for educational speed-up of slow transients (capacitors).

### R8. Physics and visuals are separate
- Visual components **read** a read-only `ElectricalState` struct. They contain no physics and never write back.
- A visual bug must not be able to corrupt the solver.

### R9. Performance
- No heap allocation in the solve loop (reuse matrix/vector buffers).
- Only re-solve when the circuit changed or a component has time-dependent state (e.g., a charging capacitor).
- Measure solve time on Quest. Budget: **< 2 ms per frame** for the simulation at 20 nodes / 30 components.

### R10. Scope discipline
- Do not add features not listed in the current phase.
- Do not rename or refactor files outside the phase's scope.
- Do not change public APIs used by XR/breadboard code without asking.

---

## 3. Core contracts

Written as signatures only. The exact implementation belongs to the phase work.

### 3.1 Component contract
Every component implements:

```
Stamp(StampContext ctx)               // pure: add conductances / sources to the matrix
UpdateState(SolveResult r, double dt) // once per accepted step: advance charge, heat, health
ElectricalState State { get; }        // read-only snapshot for visuals/hints
```

`StampContext` provides: node indices of this component's terminals, previous-iteration node voltages, `dt`, and helpers to stamp a conductance, a current source, or a voltage source.

### 3.2 ElectricalState (read-only snapshot)
`Voltage` (across), `Current` (through), `Power`, `Health` (1 = fine, 0 = blown), `Stress` (0 to 1 fraction of rating), `Charge` (capacitors), `IsBlown`, `PolarityReversed`.

Visuals, the future hint system, and tests all read this. Nothing else.

### 3.3 Non-linear components
Use a **companion model**: at each NR iteration, linearize around the previous voltage guess and stamp an equivalent conductance plus current source. The solver treats everything as linear within one iteration.

### 3.4 Solver pipeline (per simulation step)
```
1. Build/refresh node map from netlist (only if topology changed)
2. repeat (outer loop, max 5):
     a. repeat (NR loop, max ~50 iterations):
          - clear matrix
          - every component Stamp() using last iteration voltages
          - add GMIN
          - solve with partial pivoting
          - NaN/Infinity guard
          - check convergence (|dV| < 1e-6 and relative tolerance)
        if not converged: fall back to last good solution, raise fault event
     b. every component UpdateState(result, dt)
     c. if any component changed failure status: continue outer loop, else break
3. Publish SolveResult and ElectricalState to readers (visuals, UI, tests)
```
Linear-only circuits converge in 1 iteration, so this costs nothing extra for resistor networks.

---

## 4. Phases

Each phase has a **gate**: all listed tests must pass before moving on.

---

### Phase 0: Baseline and test harness

**Tasks**
1. Audit: does the solver currently read scene objects or a data structure? Report findings. If scene-dependent, extract a **netlist layer** (R1). Breadboard/VR code builds the netlist; the solver consumes it.
2. Set up Unity **EditMode tests** (assembly definitions so the simulation compiles without XR dependencies).
3. Write a test helper that builds circuits in code (e.g., `Circuit.Add(battery).Add(resistor).Connect(...)`) without any scene.
4. Convert every bug in Section 1's list into a failing test.

**Gate:** Test project runs headless. Known bugs exist as red tests. The solver runs from a pure netlist with no scene reference.

---

### Phase 1: Component contract

**Tasks**
1. Introduce `SimConstants`, `ElectricalState`, `StampContext`, and the three-method component contract (Section 3).
2. Port **Resistor** and **Battery (ideal, no internal resistance yet)** to the contract.
3. Wires/jumpers modeled as `R_WIRE`.
4. Keep the old test results unchanged (no behavior change yet).

**Gate:** Previously passing circuits give identical results. `Stamp()` has no side effects (verify by a test that calls `Stamp()` twice and checks identical matrices).

---

### Phase 2: Solver hardening

**Tasks**
1. Add `GMIN` to every node.
2. Partial pivoting; singular detection (R6).
3. Newton-Raphson loop with iteration cap and convergence checks (Section 3.4).
4. Outer failure loop with latching support (R4).
5. NaN/Infinity guard with last-good-solution fallback.
6. Fixed timestep accumulator with step cap (R7).
7. Buffer reuse, no per-solve allocation (R9).

**Gate (tests):**
- Dead short across a battery: finite, no NaN. (Battery still ideal here, so this proves the guard and `R_WIRE` clamp.)
- Battery with nothing connected: finite.
- Fully open circuit: all currents about 0, finite.
- Floating sub-circuit (not connected to ground): finite.
- Resistor value 0 and extremely large: finite.
- Run 10,000 random circuits (random topology, random values): zero NaN/Infinity outputs.

---

### Phase 3: Realism pack (Battery, Resistor, Bulb, LED)

**3.1 Battery**
- Thevenin model: ideal source + series internal resistance (default **0.1 Ω**, configurable per battery type).
- Series batteries must sum, and reversed batteries must subtract.
- Optional (later): finite capacity / voltage sag. Not in this phase.

**3.2 Resistor**
- Power rating (e.g., 0.25 W default).
- Track **accumulated thermal energy** (heat model): `heat += (P - cooling*(heat)) * dt`, simple first-order thermal model. Health falls as heat exceeds the rating's threshold, with a short grace period. Choose constants so a 2x overload fails in seconds, 10x in a fraction of a second.
- Blown: conductance becomes `G_OPEN`, latched.
- `Stress` = P / rating, exposed for visuals (warm glow, smoke).

**3.3 Bulb (incandescent)**
- Modeled as a resistor with a power limit, rated voltage and rated power (e.g., 3 V / 0.5 W gives R = V²/P = 18 Ω).
- Optional: resistance rises with temperature (hot filament). Only if the owner asks. Default is constant R.
- Brightness derived from **P / P_rated**, clamped for visuals (can exceed 1 for over-bright burn out).
- Overpower accumulates heat, then blows, and a blown bulb is `G_OPEN`, latched.

**3.4 LED**
- Shockley diode with series resistance: `I = Is * (exp(V / (n*Vt)) - 1)`, parameters per color (typical red: Vf about 1.8 to 2.1 V at 10 mA).
- Companion model for NR (R2). Voltage-step limiting per iteration to prevent `exp` overflow (R6).
- Max current rating (e.g., 20 mA continuous). Exceeding it accumulates heat, then blows. Blown = `G_OPEN`, latched.
- Reverse bias: no conduction (GMIN-level leakage), with a reverse-breakdown limit if desired.
- Brightness derived from **current I**, not voltage.

**Gate (tests, Section 5):** battery math, series/parallel bulbs, blown-component behavior, LED operating point.

---

### Phase 4: Capacitor

**Model**
- Backward-Euler companion model: conductance `G = C/dt` in parallel with a history current source `I_hist = G * V_prev`. State: `V_prev` / charge, updated only in `UpdateState`.
- Pure-function stamp (R2): history comes from state set in the previous `UpdateState`.

**Ratings and failure**
- Rated voltage. Exceeding it, then stress accumulates, then blown. Blown capacitor becomes `G_OPEN`, latched (simplest and safe).
- Electrolytic polarity: reversed polarity above a small threshold, then stress and failure.
- Optional later: leakage resistance in parallel (very large R).

**Time scale**
- Respect `SimTimeScale` (R7). Default 1x. A UI toggle for "fast time" is optional and separate.

**Visual feedback (read `ElectricalState` only, R8)**
- Charge level: emissive/fill ramp on the body or a charge gauge.
- Polarity marking visible on the model.
- Stress state: pulse/bulge animation as `Stress` approaches 1.
- Failure: pop effect + smoke, then a dead model.
- Demo to ship: capacitor in series with a resistor and a bulb: the bulb flashes then fades as the cap charges.

**Shop integration (last step)**
- Add the capacitor to the shop only after the gate below passes. Shop entry should define part values (e.g., 10 µF, 100 µF, 1000 µF) and ratings.

**Gate:** RC tests in Section 5 pass.

---

### Phase 5: Visual feedback layer

**Tasks**
1. A `ComponentVisual` base that subscribes to a component's `ElectricalState`.
2. Implementations: BulbVisual (brightness from P), LEDVisual (brightness from I, color per type), ResistorVisual (heat tint, smoke at high Stress), CapacitorVisual (see Phase 4), BatteryVisual (optional: warm when heavily loaded).
3. Failure effects (LED blast, smoke) triggered by the **transition** in `IsBlown`, not by polling thresholds.
4. All visuals are pooled and have no per-frame allocation (Quest budget).

**Gate:** Visuals can be disabled entirely and every physics test still passes (proves separation).

---

### Phase 6: Sandbox acceptance (defines "complete")

All must pass as automated tests (Section 5) **and** be manually verified in VR on device. Plus:
- 20+ components with no NaN and within the performance budget (R9).
- Removing/unsnapping parts mid-simulation never crashes or leaves stale state.
- Shop-purchased parts of each type behave identically to the test fixtures.

---

## 5. Acceptance tests (reference values)

The values below use these defaults. Replace them with the project's actual battery/bulb parameters if different, and recompute the expected values by hand.
- Battery: **1.5 V, r_int = 0.1 Ω** each
- Bulb: **50 Ω** (treat as a pure resistor for these tests)

| # | Circuit | Expected | Tolerance |
|---|---|---|---|
| T1 | 3 batteries in series, 100 Ω load | V_source = 4.5 V, R_int = 0.3 Ω, **I = 4.5 / 100.3 = 44.87 mA** | 0.1% |
| T2 | T1 with one battery reversed | V_source = 1.5 V (1.5+1.5-1.5), R_int = 0.3 Ω, **I = 1.5 / 100.3 = 14.95 mA** | 0.1% |
| T3 | 3 batteries, 5 bulbs in **parallel** | R_eq = 10 Ω, I_total = 4.5 / 10.3 = **0.4369 A**, V_terminal = **4.369 V**, each bulb I = **87.4 mA** | 0.1% |
| T4 | 3 batteries, 5 bulbs in **series** | R_total = 250 Ω, I = 4.5 / 250.3 = **17.98 mA**, each bulb V = **0.899 V** | 0.1% |
| T5 | T3 with one bulb blown (open) | Remaining 4 bulbs: I_each = **V/50** with new V = 4.5 − I_total·0.3 where R_eq = 12.5 Ω, so **V ≈ 4.395 V, I_each ≈ 87.9 mA** | 0.1% |
| T6 | T4 with one bulb blown (open) | Loop current about **0** (< 1 nA), all bulbs dark | abs 1 nA |
| T7 | Dead short across 1 battery (R_wire only) | Finite. I = 1.5 / (0.1 + 0.001) about 14.85 A. Components flagged overstressed. No NaN. | finite |
| T8 | Battery alone, nothing connected | I about 0, V_terminal = 1.5 V, finite | finite |
| T9 | Voltage divider: 4.5 V source (r=0.3), R1=1 kΩ, R2=2 kΩ | I = 4.5 / 3000.3 = 1.4998 mA, V_R2 = **2.9997 V** | 0.1% |
| T10 | RC charge: 4.5 V source (r=0.3), R=1 kΩ, C=100 µF, dt=1 ms | tau = 1000.3 × 1e-4 = 0.10003 s. At t = tau: **V_C ≈ 4.5 × (1 − e⁻¹) = 2.845 V** | 2% (backward Euler error) |
| T11 | RC at t = 5·tau | V_C ≥ 99% of 4.5 V | 1% |
| T12 | LED + 330 Ω from 5 V (r about 0.1 Ω), red LED | Vf in 1.7 to 2.2 V range, **I ≈ (5 − Vf)/330 ≈ 8.5 to 10 mA**, brightness > 0 | range |
| T13 | LED, current forced above rating long enough | Blown within the specified time, latched, loop current about 0 afterward | state |
| T14 | LED reverse-biased | I < 1 µA | abs |
| T15 | Resistor overloaded 10x rating | Blows quickly, latched, series loop current about 0, parallel branch carries on | state |
| T16 | Capacitor over-voltage | Stress rises to 1, then blown, latched | state |
| T17 | Random 10,000 circuits | Zero NaN/Infinity, zero exceptions | exact |
| T18 | Stamp purity | Two consecutive `Stamp()` calls produce identical matrices | exact |
| T19 | Visual separation | All tests pass with all Visual components disabled | exact |
| T20 | **(B1)** Rail node identity | For every rail strip, all holes map to the **same node ID**. `+` rail and `-` rail never share a node. Tested for every rail on the board model. | exact |
| T21 | **(B1)** Rail circuit | Battery `+`/`-` into two different holes of the same rail, LED + resistor loaded from rail holes far apart (first hole vs last hole): same current as the same circuit wired directly. | 0.1% |
| T22 | **(B1)** Validator vs solver agreement | For T20/T21 layouts, `IsCircuitValid` and the solver agree on which nodes are connected. | exact |
| T23 | **(B2)** Two LEDs in **series** with one resistor, first LED forced to blow | After blow: loop current < 1 nA, **second LED brightness = 0**, both dark. | abs 1 nA |
| T24 | **(B2)** Two LEDs in **series**, second LED forced to blow instead | Same result: loop dead, first LED dark. (Order must not matter.) | abs 1 nA |
| T25 | **(B2)** Two LEDs in **parallel**, each with its own resistor, first LED blows | Second LED keeps glowing at its own current (set by its own resistor and the source), first is dark and carries about 0 A. | 0.1% |
| T26 | **(B2)** Two LEDs in **parallel** with **no** resistors (direct across the battery) | Current is limited by battery internal resistance. Nothing is NaN. LED with the larger current exceeds its rating first, and when it blows the survivor takes all the current and is stressed (it may blow next). Final state is deterministic and finite. | finite, state |

**Cross-check (recommended):** For T1 to T16, generate equivalent SPICE netlists and compare against Ngspice results once the Ngspice integration exists. Treat Ngspice as the reference, and the hand calculations as the sanity check.

**Recompute rule:** If battery or bulb defaults differ from those above, the AI must recompute expected values by hand and show the working in the test comments. Never copy expected values from the solver's own output.

---

## 6. Prompt template for each phase (owner uses this)

```
CONTEXT: OpenLab VR (see OPENLAB_MASTER_PLAN.md, attached). Unity <version>, Built-in RP.
TASK: Phase <N> only: <phase title>.
FILES PROVIDED: <list of existing files relevant to this phase>
RULES: Obey Section 2 (R1 to R10) strictly. Do not modify files outside: <allowed files>.
STEP 1: Before coding, tell me your understanding, files you'll touch, your approach, and risks. Wait for my approval.
STEP 2: Implement, then show which acceptance tests (Section 5, IDs: <list>) now pass.
OUTPUT: Changed files, a short explanation of the design decisions, and anything you were unsure about.
```

---

## 7. Adding a new component later (the "AI-expansion" checklist)

Do this only after Phase 6. Give the AI the component contract (Section 3), one finished component as an example (Resistor is the reference), and this checklist.

1. Define parameters, ratings, and the physical model on paper (equations, units).
2. Implement `Stamp()` as a pure function. Non-linear? Use a companion model with limited voltage steps.
3. Implement `UpdateState()` for any internal state (heat, charge, health).
4. Define failure behavior: what stamp does it switch to when blown, and is it latching?
5. Expose `ElectricalState` fields. Never expose physics internals to visuals.
6. Write acceptance tests with **hand-calculated** expected values *before* the implementation.
7. Add a visual that reads `ElectricalState` only.
8. Add the shop entry with parameter presets.
9. Verify: no allocation in `Stamp`/`UpdateState`, no NaN under random-circuit fuzz (T17 extended with the new part).

---

## 8. Future: Learning mode and troubleshooting levels (design hooks, not built now)

Do not implement these before Phase 6. Do not make decisions in earlier phases that would block them.

- **Two modes:** Free Sandbox (all parts, no guidance) and Learning Levels (guided).
- **Levels as data** (ScriptableObjects): goal, allowed parts, steps, hints, success conditions.
- **Validation by behavior, not wiring layout.** Success is expressed as measurable conditions on the solved state ("LED current between 5 and 20 mA", "no component Stress above 0.8"). There are many valid wirings, so a layout comparison would reject correct answers.
- **Diagnosis rules** read the netlist and `ElectricalState` to produce messages: no closed path, battery reversed, over-current, missing series resistor, floating node, blown component.
- **Troubleshooting levels via fault injection:** a pre-built circuit with a preset fault (open resistor, wrong value, reversed LED, blown bulb). The failure/latching mechanism from Phase 2 and 3 is reused.
- **Event stream** from the netlist (connected, disconnected, blown, value changed) powers step-by-step guidance and hint triggers.

**Requirement from earlier phases to keep this possible:** the netlist is queryable (R1), `ElectricalState` is complete and read-only (R8), and failure is observable as an event.

---

## 9. Out of scope (for now)

- Transistors, op-amps, AC sources, inductors (candidates after Phase 6, possibly via Ngspice).
- Ngspice/SPICE integration (separate plan; this plan's tests will be reused as reference cases).
- Electron-flow VFX Graph, wire textures, lab environment, shop economy, schematic view (separate tracks; they consume `ElectricalState`).