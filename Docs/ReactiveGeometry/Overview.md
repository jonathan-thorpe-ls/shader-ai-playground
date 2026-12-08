# Reactive Geometry Framework

Design, implementation roadmap, and shared contracts for GPU-resident
procedural geometry in the `ReactiveGeometry` Unity project.

This overview covers geometry generation, topology, simulation, deformation,
rendering, validation, and debugging. Audio, Timeline, manual control, typed
signal processing, and provider routing are defined separately in the
[Control Signals overview](../ControlSignals/Overview.md).

The detailed design incorporates:

- [stub1.md](../Stubs/stub1.md): core GPU generation, simulation, and rendering;
- [stub2.md](../Stubs/stub2.md): additional generators and a shared geometry contract;
- [stub3.md](../Stubs/stub3.md): geometry metadata, attributes, and deformation fields;
- [stub4.md](../Stubs/stub4.md): the geometry-facing side of provider-independent interaction.

Where a stub proposes incompatible layouts, this overview and the phase
documents are authoritative.

## 1. Vision

Build a reusable, GPU-resident framework for generating procedural structures,
simulating their connected elements, deforming them, and rendering or
debugging them in real time.

Each generated structure is more than a mesh. It is a self-describing
procedural structure containing:

- rendering primitives;
- simulation topology;
- rest-state geometry;
- typed semantic metadata;
- physical and interaction response properties;
- live state owned by simulation or deformation modules.

Generation, simulation, deformation, interaction consumption, and rendering
remain independent. They communicate through explicit resource and control
contracts rather than geometry-specific code paths.

## 2. Real-time requirements

This is a performance-focused real-time system across every phase.

- Features define supported topology presets and hardware/API context.
- Frame, dispatch, memory, and managed-allocation budgets are acceptance
  criteria, not later polish.
- Runtime paths avoid per-frame topology rebuilds and GPU-to-CPU vertex
  readback.
- GPU work, buffer capacity, solver iterations, and substeps are bounded.
- Representation and storage changes require profiling on representative
  small, medium, and large cases.

Correctness and stability are established before increasing topology
complexity. Profiling reports CPU frame cost, available GPU timing, dispatch
count, buffer sizes, allocation churn, substeps, and dropped simulation time.

## 3. Scope

### In scope

- Compute-shader geometry generation.
- Shared GPU resource ownership and disposal.
- Triangle, line, point, and future cell-based geometry.
- Deterministic simulation connectivity independent of rendering indices.
- Neighbour-based spring and wave simulation.
- Typed geometry attributes across multiple domains.
- Reusable deformation and path fields.
- URP mesh-bridge and procedural/indirect rendering.
- Runtime visualisation, validation, profiling, and leak checks.
- Generic control-slot consumers for external control systems.

### Out of scope

- Audio capture or analysis.
- Timeline, clip, and curve authoring.
- Signal-graph compilation or provider routing.
- Gesture recognition and provider-specific XR tracking.
- Per-frame CPU deformation of production geometry.
- Per-frame GPU-to-CPU vertex readback.
- A deformation field tied to a particular generator when semantic
  attributes can describe the required input.

## 4. Design principles

1. **The GPU is the runtime source of truth.** Current positions, velocities,
   and dynamic interaction state remain GPU-resident.
2. **Generation and simulation are independent.** A new generator does not
   require a new simulation solver.
3. **Rendering and simulation topology are separate.** One may use triangles
   while the other uses spring or graph edges.
4. **Generated structures are self-describing.** They declare typed
   attributes, domains, formats, units, and lifetimes.
5. **Dependencies are explicit.** A field declares its required attributes and
   fails clearly when they are unavailable.
6. **Physical and visual deformation are distinct.** Physics writes
   simulation state; render-only effects add bounded secondary displacement.
7. **Updates are race-safe.** Each compute thread writes only its own output,
   or uses an explicitly designed reduction.
8. **Simulation is composable.** Springs, shear, bending, propagation,
   constraints, and external fields are independent contributions.
9. **Determinism is scoped.** Integer/topology output should match on the same
   tested GPU/API; floating-point output uses documented tolerances.
10. **State and work are bounded.** Unconstrained iteration, per-frame
    readback, topology rebuilding, and transient allocations are excluded.

## 5. Architecture

```text
                    Geometry generator
                            |
              +-------------+-------------+
              |                           |
       Render primitives            Simulation topology
       and rest geometry            and rest lengths
              |                           |
              +-------- Attributes -------+
                            |
          +-----------------+-----------------+
          |                 |                 |
   Static metadata    Dynamic state    External controls
                                         (generic slots)
          |                 |                 |
          +-----------------+-----------------+
                            |
                    Compute simulation
              forces / constraints / propagation
                            |
                 +----------+----------+
                 |                     |
          Mesh bridge draw     Procedural / indirect draw
                 |                     |
                 +----------+----------+
                            |
                         URP output
```

### Module boundaries

| Module | Responsibility | Must not own |
| --- | --- | --- |
| Generator | Rest geometry, primitives, topology, and generated metadata | Per-frame simulation or source-specific capture |
| Resource core | Buffer capacities, aliases, ownership, and disposal | Generator-specific behaviour |
| Attribute system | Typed descriptors, availability, and shader binding | Implicit interpretation of same-format data |
| Simulation | Forces, integration, constraints, propagation, and normals | Knowledge of how geometry was generated |
| Path deformation | Path samples, transported frames, and vertex reconstruction | Tube-specific generation or signal acquisition |
| Rendering | Materials, draw scheduling, and view-dependent work | Simulation decisions |
| Validation/debug | Checks, visualisation, profiling, and diagnostics | Production mutation except explicit debug tools |

## 6. Canonical geometry contract

Every generator plans capacities on the CPU and records GPU generation
commands into one shared resource. `GeometryLayout`, `GeometryResource`,
topology buffers, attributes, live mesh backing, and validation form the
contract established by Phase 1.

Conceptual interface:

```csharp
public interface IGeometryGenerator
{
    GeometryLayout Plan();
    void Record(CommandBuffer command, GeometryResource target);
}
```

### Required outputs

| Output | Required for |
| --- | --- |
| Rest positions | Every generator |
| Render primitives or an indirect draw representation | Visible geometry |
| Simulation connectivity | Simulated geometry |
| Rest lengths and edge types | Spring and constraint systems |
| Counts and capacities | Allocation and indirect work |
| Bounds and orientation | Culling and validation |
| Attribute definitions and generated values | Self-description |

Core storage includes rest positions, CSR neighbours, committed edges and
edge metadata, rendering primitives, vertex-to-face incidence, dynamic
position/normal backing, simulation ping-pong buffers, optional previous
positions, draw/dispatch arguments, and validation counters.

CSR is the canonical neighbourhood representation. A fixed-width view may
be generated only when representative profiling justifies it.

## 7. Geometry attributes and metadata

Every attribute definition states its:

- stable ID;
- domain;
- format and shader stride;
- interpolation rule;
- static or dynamic lifetime;
- unit and interpretation;
- useful nominal range;
- producer;
- optional shader binding name.

Domains are `Vertex`, `Corner`, `Edge`, `Primitive`, `Region`, and
`Geometry`. Discrete IDs such as `RegionId`, `BranchId`, and `CellId` must
not be smoothly interpolated.

### Attribute families

- **Core:** rest position/normal/tangent, local coordinates, region ID,
  boundary weight, neighbour count, curvature, edge rest length.
- **Structural:** distance from root or boundary, local/tip distance,
  generation depth, parent/branch ID, direction, tip and junction weight.
- **Physical:** mass, stiffness, damping, constraint weight, wave speed and
  attenuation.
- **Interaction consumption:** sensitivity, weighting, and constraint
  attributes used by generic source fields.
- **Dynamic:** excitation, wave value, deformation weight, and local masks.

Static attributes remain separate from frequently updated state. Dynamic
buffers are allocated only when requested. Consumers validate ID, domain,
format, and lifetime; matching stride alone is insufficient.

## 8. Deformation fields

A deformation field reads geometry metadata, simulation state, and external
controls, then produces a force, displacement, or dynamic attribute.

Representative fields:

| Field | Typical inputs |
| --- | --- |
| Root wave | distance from root, time, speed, attenuation |
| Surface ripple | local coordinate, source position, decay |
| Radial pulse | radial direction, radius, phase |
| Branch bend | direction, stiffness, external force |
| Graph propagation | CSR topology, excitation |
| Curvature response | curvature, sensitivity |
| Source-driven response | normalized controls and response weights |
| Path deformation | path state, controls, frames, deformation weights |

Physical fields normally contribute acceleration or constraints. Direct
position offsets are reserved for controlled visual-only effects.

Each field declares required attributes, required external controls, produced
state, and an explicit blend rule such as additive, weighted, minimum,
maximum, or precedence.

## 9. Generators

All generators use the canonical resource contract while allowing rendering
primitives and simulation connectivity to differ.

- **Icosphere:** completed in Phase 1 with canonical geodesic indexing,
  welded topology, CSR neighbours, normals, and URP mesh-bridge rendering.
- **Parametric surfaces:** grids, open surfaces, cylinder, torus, Möbius
  strip, and analytic tubes with `u/v`, wrapped topology, boundary metadata,
  analytic normals, and optional simulation edges.
- **Curves and tubes:** line, helix, torus knot, Lissajous, and Catmull-Rom
  paths with rotation-minimising frames, optional caps, and longitudinal and
  radial topology.
- **Branching graph:** deterministic rooted branch plans, parent/child
  metadata, branch paths, junction and tip weights, and optional tube skins.
- **Particle network:** GPU spatial-grid neighbour discovery instead of
  all-pairs search, with point/billboard and line/procedural rendering.
- **Voronoi structure:** a later advanced generator requiring deterministic
  region identity, shared boundaries, adjacency, and bounded memory before
  integration.

## 10. Simulation

### Baseline mass-spring model

The simulation owns position/velocity ping-pong buffers, rest positions, mass,
stiffness, damping, structural connectivity, and rest lengths:

\[
F_{ij}=k_s(d_{ij}-L_{ij})\frac{P_j-P_i}{d_{ij}}
\]

Each vertex thread reads neighbours and writes only its own output. Semi-
implicit Euler uses a fixed timestep and bounded substeps. Optional additions
include restoration, velocity/displacement limits, edge-length constraints,
and justified area/volume constraints.

`EdgeType` distinguishes structural, shear, bending, long-range, and
secondary constraints without requiring a separate solver.

### Connectivity propagation

The framework supports:

- diffusive excitation for spreading energy;
- damped second-order propagation for oscillatory motion.

Both operate over committed graph topology. Region and distance attributes
may shape responses but do not replace graph propagation.

### Stability

A solver is complete only when it demonstrates stable rest state, elastic
recovery, bounded extremes, correct ping-pong behaviour, expected impulse
propagation, valid finite values, and stability across documented timestep,
stiffness, and spacing ranges.

## 11. Path and branch deformation

A path is a canonical sequence of samples with arc length, tangent,
transported-frame, and closure metadata. Tube vertices retain immutable
coordinates relative to the path. Deforming path samples reconstructs live
positions and frames without changing cross-section, coordinates, vertex
count, or connectivity.

The shared path layer supports bend, twist, longitudinal wave, constraints,
and recovery. Branching geometry reuses this contract: branch hierarchy and
metadata describe ownership and sensitivity, while path deformation performs
the spatial work.

## 12. Rendering

### Mesh bridge

Use GPU-writable `Mesh` buffers when stock URP or Shader Graph materials,
depth/shadow passes, or standard rendering behavior are required. Positions
and normals are written directly into dynamic streams.

### Procedural and indirect drawing

Use `Graphics.RenderPrimitives*` for line/graph geometry, particles, glyphs,
debug overlays, and variable-count outputs.

### Normals and bounds

- Recompute normals after physical deformation.
- Use vertex-to-face incidence with race-safe per-vertex accumulation.
- Preserve analytic normals as attributes and compare them with generic
  recomputation.
- Update bounds only after generation or on bounded scheduling events.
- Reserve motion vectors and previous positions for a dedicated future spike.

## 13. External controls and interaction

Reactive geometry consumes normalized values through generic control-slot
adapters. It does not inspect XAS files, Unity Timeline, animation curves, or
XR providers.

Interaction effects are represented as source volumes, continuous fields,
discrete events, or persistent constraints. Geometry response profiles use
attributes such as touch, push, grab, impact, and constraint weights. Source
tracking, gesture interpretation, and provider adaptation belong to the
Control Signals area.

## 14. Validation, debugging, and performance

For every generator, validate:

- index ranges and cardinalities;
- duplicate and self-edge policies;
- symmetric adjacency where required;
- finite positive rest lengths;
- consistent winding and expected manifold/boundary properties;
- Euler characteristics where the topology defines one;
- expected resource cleanup and no registered GPU leaks.

For simulation, validate unchanged rest state, local impulse propagation,
damping and recovery, bounded maximum input, ping-pong state, deterministic
topology, and regeneration/resize lifecycle.

Provide attribute colourisation, wireframe and edge views, vertex/normal/
tangent glyphs, rest/live overlays, topology and boundary highlighting,
picking and inspection, source-field visualisation, and a buffer ownership
report.

Record vertex, edge, primitive, and region counts; GPU memory; generation,
simulation, normals, and draw cost; frame and dispatch cost; stability range;
substep count; allocation churn; and buffer reuse.

## 15. Phase roadmap

1. [Phase 1 — Geometry generators, metadata, and visualisation](Phase1-GeometryGenerators.md) **complete**
2. [Phase 2 — Dynamic neighbour simulation](Phase2-DynamicNeighbourSimulation.md) **complete**
3. [Phase 3 — Fields, operators, and debugging](Phase3-FieldsOperatorsDebugging.md) **complete**
4. [Phase 4 — Surface generators and dynamic deformation](Phase4-SurfaceGeneratorsDynamicDeformation.md) **complete**
5. [Phase 5 — Fundamental path deformation](Phase5-FundamentalPathDeformation.md) **complete**
6. [Phase 6 — Branching graphs](Phase6-BranchingGraphs.md) **complete**, after the [rework](Rework.md)

Phase documents 2 to 6 start with an *Implementation status* section that
lists where the code departs from its plan. [Rework](Rework.md) records the
architectural changes made after Phase 6 (one path pipeline, one host
component, CPU generators, ring-hull branch mesh, deformer control slots).

Dependency order is strict:

```text
Phase 1: Generator and topology foundation
    |
Phase 2: Stable neighbour simulation
    |
Phase 3: Metadata operators, fields, and debug tools
    |
Phase 4: Surface generators and dynamic deformation
    |
Phase 5: Path deformation
    |
Phase 6: Branching graphs
```

Use the simplest topology that proves the next architectural capability:
icosphere for simulation, grid for surface waves and first external touch,
tube for frame/directional metadata, branching graph for root distance,
particle network for spatial queries, and Voronoi for regional semantics.

Control Signals phases are downstream consumers, not prerequisites for a
geometry-only implementation. Follow the [Control Signals roadmap](../ControlSignals/Overview.md)
when adding source acquisition, Timeline authoring, or provider routing.

## 16. Definition of done

A phase is complete only when:

1. EditMode and/or PlayMode tests cover the feature;
2. topology and numeric output are validated;
3. lifecycle tests leave no registered GPU leaks;
4. GPU state is not read back per frame;
5. common interfaces remain reusable across generators;
6. a scene or sample demonstrates the feature;
7. console, shader, and diagnostic errors are clean;
8. formats, limits, and settings are documented;
9. supported sizes are measured;
10. supported presets meet documented frame, dispatch, memory, and allocation
    budgets;
11. runtime generation, deformation, and simulation do not introduce
    uncontrolled iteration or allocation.
