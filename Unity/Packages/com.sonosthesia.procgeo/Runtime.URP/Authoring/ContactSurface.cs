using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Sonosthesia.ProcGeo
{
    /// <summary>
    /// Makes a simulated host a surface that spheres touch (Reactive Geometry Phase 8, plan §5.3 to
    /// §5.7): the surface's side of a touch (strike gain, contact scale, rest speed, restitution,
    /// friction, tint, glow gain and limit) and the room for spheres. Owns the contact stage while
    /// the host's simulation exists, gathers the <see cref="ContactSphereSet"/>s below the host and
    /// the <see cref="ContactProbe"/>s that name it, and draws their spheres. Needs a
    /// <see cref="SurfaceWave"/> on the host: a touch strikes the wave. No Unity physics.
    /// Since Phase 9 it also hands touches to scripts (<see cref="AddTouchListener"/>): the touch
    /// records are read back, asynchronously, only while a listener is registered (Design §6.5).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class ContactSurface : HostBoundComponent, ISimulationStageSource, IContactFrameSource
    {
        [SerializeField] private ContactSurfaceSettings settings = ContactSurfaceSettings.Default;
        [SerializeField, Range(1, ContactStage.MaximumCapacity), Tooltip("Room for spheres and probes (D12): every step tests each against every triangle.")]
        private int capacity = ContactStage.DefaultCapacity;

        private const int StrikeGainSlot = 0;
        private const int GlowGainSlot = 1;
        private const int RestitutionSlot = 2;
        private const int TintSlot = 3;
        private static readonly GeometryParameter[] ParameterList =
        {
            FloatParameter("contactSurface", "strikeGain"),
            FloatParameter("contactSurface", "glowGain"),
            FloatParameter("contactSurface", "restitution"),
            Vector3Parameter("contactSurface", "tint"),
        };

        private static Material _fallbackMaterial;

        private readonly List<ContactSphereSet> _sets = new();
        private readonly List<ContactProbe> _probes = new();
        private readonly List<int> _probeSlots = new();
        private readonly List<Vector2Int> _groups = new();
        private readonly List<Vector2Int> _touchGroups = new();
        private readonly List<Component> _touchOwners = new();
        private readonly List<IContactTouchListener> _touchListeners = new();
        private ContactStage.SphereProperties[] _layout;
        private ContactStage _stage;
        private NeighbourSimulation _simulation;
        private GameObject _drawer;
        private MeshRenderer _renderer;
        private Bounds _staticBounds;
        private bool _layoutDirty;
        private string _problem;
        private string _reported;
        private int _droppedSpheres;

        protected override GeometryParameter[] ParameterTable => ParameterList;

        public ContactSurfaceSettings Settings
        {
            get => settings;
            set => settings = ContactSurfaceSettings.Validate(value);
        }

        public int Capacity
        {
            get => capacity;
            set
            {
                capacity = Mathf.Clamp(value, 1, ContactStage.MaximumCapacity);
                Reattach();
            }
        }

        /// <summary>The contact stage, while the host's simulation exists; otherwise null.</summary>
        public ContactStage Stage => _stage;
        public string Problem => _problem;
        public IReadOnlyList<ContactSphereSet> Sets => _sets;
        public IReadOnlyList<ContactProbe> Probes => _probes;
        /// <summary>The hidden renderer that draws the spheres, while the stage exists.</summary>
        public MeshRenderer SphereRenderer => _renderer;

        /// <summary>The settings the stage runs with: the serialized ones and any parameter set from outside.</summary>
        public ContactSurfaceSettings CurrentSettings
        {
            get
            {
                ContactSurfaceSettings current = settings;
                current.strikeGain = Controlled(StrikeGainSlot, settings.strikeGain);
                current.glowGain = Controlled(GlowGainSlot, settings.glowGain);
                current.restitution = Controlled(RestitutionSlot, settings.restitution);
                Vector3 tint = Controlled(TintSlot, new Vector3(settings.tint.r, settings.tint.g, settings.tint.b));
                current.tint = new Color(tint.x, tint.y, tint.z, 1f);
                return ContactSurfaceSettings.Validate(current);
            }
        }

        /// <summary>
        /// The host's rest bounds, in its object space (<see cref="ProceduralMeshRenderer.RestBounds"/>):
        /// the rest shape as generated, which a touch's <see cref="ContactTouch.RestPoint"/> lies on.
        /// </summary>
        public Bounds RestBounds => Target is ProceduralMeshRenderer host ? host.RestBounds : default;

        /// <summary>The scripts told of touches; they stay registered when the stage is made again.</summary>
        public int TouchListenerCount => _touchListeners.Count;

        /// <summary>The reading's counters (Design §6.5), of the stage as it is now; zero without one.</summary>
        public ContactTouchCounters TouchCounters => _stage != null ? _stage.TouchReader.Counters : default;

        /// <summary>
        /// Tells <paramref name="listener"/> of every touch from the next snapshot on; the first
        /// listener starts the reading. Register in <c>OnEnable</c>. Kept when the host generates its
        /// geometry again: the open touches then end with <see cref="ContactTouchEnd.Reset"/>.
        /// </summary>
        public void AddTouchListener(IContactTouchListener listener)
        {
            if (listener == null || _touchListeners.Contains(listener)) return;
            _touchListeners.Add(listener);
            _stage?.TouchReader.AddListener(listener);
        }

        /// <summary>Stops telling <paramref name="listener"/>; the last one removed stops the reading.</summary>
        public void RemoveTouchListener(IContactTouchListener listener)
        {
            if (!_touchListeners.Remove(listener)) return;
            _stage?.TouchReader.RemoveListener(listener);
        }

        /// <summary>
        /// The <see cref="ContactSphereSet"/> or <see cref="ContactProbe"/> that a touch's
        /// <see cref="ContactTouch.Group"/> names, or null.
        /// </summary>
        public Component TouchOwner(int group) =>
            group >= 0 && group < _touchOwners.Count ? _touchOwners[group] : null;

        /// <summary>
        /// <paramref name="touch"/> in world space: its points and normal through the host's
        /// transform, its radius, depth and speeds times the host's scale (uniform, D9). The impulse,
        /// mass and contact time are the solver's and stay as they are.
        /// </summary>
        public ContactTouch TouchToWorld(in ContactTouch touch)
        {
            ContactTouch world = touch;
            if (Target is not ProceduralMeshRenderer host) return world;
            Transform t = host.transform;
            float scale = Mathf.Abs(t.lossyScale.x);
            world.Point = t.TransformPoint(touch.Point);
            world.RestPoint = t.TransformPoint(touch.RestPoint);
            world.Normal = t.TransformDirection(touch.Normal);
            world.Radius *= scale;
            world.Depth *= scale;
            world.ApproachSpeed *= scale;
            world.GrazeSpeed *= scale;
            world.SurfaceSpeed *= scale;
            world.SlideSpeed *= scale;
            world.PartSpeed *= scale;
            return world;
        }

        /// <summary>The surface of a host, or null.</summary>
        public static ContactSurface Find(ProceduralMeshRenderer host)
        {
            if (host == null) return null;
            IReadOnlyList<ISimulationStageSource> sources = host.StageSources;
            for (int i = 0; i < sources.Count; i++)
                if (sources[i] is ContactSurface surface && surface != null)
                    return surface;
            return null;
        }

        public void RegisterSet(ContactSphereSet set)
        {
            if (set == null || _sets.Contains(set)) return;
            _sets.Add(set);
            set.Bind(this);
            MarkLayoutDirty();
        }

        public void UnregisterSet(ContactSphereSet set)
        {
            if (_sets.Remove(set))
                MarkLayoutDirty();
        }

        public void RegisterProbe(ContactProbe probe)
        {
            if (probe == null || _probes.Contains(probe)) return;
            _probes.Add(probe);
            MarkLayoutDirty();
        }

        public void UnregisterProbe(ContactProbe probe)
        {
            if (_probes.Remove(probe))
                MarkLayoutDirty();
        }

        /// <summary>The spheres change at once while the stage exists (Edit Mode included), otherwise when it is made.</summary>
        public void MarkLayoutDirty()
        {
            _layoutDirty = true;
            if (_stage != null)
                Layout();
        }

        public int AttachOrder => 10;

        public void AttachStages(GeometryResource geometry, NeighbourSimulation simulation)
        {
            DetachStages();
            ProceduralMeshRenderer host = Target as ProceduralMeshRenderer;
            _problem = ProblemFor(host, geometry);
            if (_problem == null)
            {
                GatherSets(host);
                _simulation = simulation;
                _stage = new ContactStage(geometry, SurfaceWave.Find(host).Stage, capacity) { FrameSource = this };
                for (int i = 0; i < _touchListeners.Count; i++)
                    _stage.TouchReader.AddListener(_touchListeners[i]);
                simulation.AddStage(_stage);
                CreateDrawer(host);
                Layout();
            }
            Report();
        }

        public void DetachStages()
        {
            if (_stage == null) return;
            _simulation?.RemoveStage(_stage);
            _stage.Dispose();
            _stage = null;
            _simulation = null;
            DestroyDrawer();
        }

        private void Reattach()
        {
            if (Target is ProceduralMeshRenderer host && host.Simulation != null && isActiveAndEnabled)
            {
                host.UnregisterStageSource(this);
                host.RegisterStageSource(this);
            }
        }

        private void GatherSets(ProceduralMeshRenderer host)
        {
            foreach (ContactSphereSet set in host.GetComponentsInChildren<ContactSphereSet>())
                if (set.isActiveAndEnabled)
                    RegisterSet(set);
        }

        /// <summary>What keeps contact from running on <paramref name="host"/>, or null.</summary>
        public string ProblemFor(ProceduralMeshRenderer host, GeometryResource geometry)
        {
            if (host == null)
                return "No host found. Put the Contact Surface on a Procedural Mesh Renderer or one of its children.";
            if (!host.SimulationEnabled)
                return "The host has no simulation: contact runs inside its steps. Turn Simulation on.";
            SurfaceWave wave = SurfaceWave.Find(host);
            if (wave == null)
            {
                // Not registered yet: while a scene opens, this component can be enabled before the
                // wave beside it. An enabled wave registers next, and the host attaches contact
                // again after it (AttachOrder), which checks again.
                SurfaceWave waiting = host.GetComponentInChildren<SurfaceWave>();
                return waiting != null && waiting.enabled
                    ? null
                    : "The host has no Surface Wave: a touch strikes the wave. Add one to the host or below it.";
            }
            if (geometry == null)
                return null;
            if (wave.Stage == null)
                return wave.Problem ?? "The Surface Wave is not running.";
            if (geometry.Layout.Topology != PrimitiveTopology.Triangles)
                return "Contact needs a triangle mesh.";
            int triangles = geometry.Layout.IndexCount / 3;
            if (triangles > ContactStage.MaximumTriangles)
                return $"The mesh has {triangles} triangles; contact takes at most {ContactStage.MaximumTriangles}.";
            Vector3 scale = host.transform.lossyScale;
            if (Mathf.Abs(scale.x - scale.y) > 1e-4f * Mathf.Abs(scale.x) || Mathf.Abs(scale.x - scale.z) > 1e-4f * Mathf.Abs(scale.x))
                return $"The host's scale {scale} is not uniform: spheres live in its object space (D9).";
            return null;
        }

        /// <summary>Rebuilds <see cref="Problem"/>; logged once per change.</summary>
        public void RefreshProblem()
        {
            ProceduralMeshRenderer host = Target as ProceduralMeshRenderer;
            _problem = ProblemFor(host, host != null && host.IsGenerated ? host.Resource : null);
            if (_problem == null && _droppedSpheres > 0)
                _problem = $"{_droppedSpheres} spheres do not fit in the capacity of {capacity} and are left out.";
            Report();
        }

        private void Report()
        {
            if (_problem == _reported) return;
            _reported = _problem;
            if (_problem != null)
                Debug.LogWarning($"{name}: {_problem}", this);
        }

        /// <summary>Gives every set and probe its slots, uploads them and draws them.</summary>
        private void Layout()
        {
            _layoutDirty = false;
            if (_stage == null) return;
            // In the order of the hierarchy, not of registration: a set's group index, which its
            // touches carry, is then its place under the host (Phase 9).
            _sets.Sort(HierarchyOrder.Compare);
            _probes.Sort(HierarchyOrder.Compare);
            Transform host = ((ProceduralMeshRenderer)Target).transform;
            _layout ??= new ContactStage.SphereProperties[ContactStage.MaximumCapacity];
            System.Array.Clear(_layout, 0, _layout.Length);
            _groups.Clear();
            _touchGroups.Clear();
            _touchOwners.Clear();
            _probeSlots.Clear();
            List<Material> materials = new();
            int next = 0, wanted = 0, setIndex = 0;
            _staticBounds = ((ProceduralMeshRenderer)Target).Resource.Mesh.bounds;
            for (int i = 0; i < _sets.Count; i++)
            {
                ContactSphereSet set = _sets[i];
                if (set == null || !set.isActiveAndEnabled || setIndex >= ContactStage.MaximumSets) continue;
                wanted += set.Count;
                int written = set.Generate(host, (uint)setIndex, _layout, next, capacity - next);
                _stage.SetSet(setIndex, set.SetData(host));
                if (written > 0)
                {
                    _touchGroups.Add(new Vector2Int(next, written));
                    _touchOwners.Add(set);
                    _groups.Add(new Vector2Int(next, written));
                    materials.Add(set.Material != null ? set.Material : FallbackMaterial);
                }
                Vector3 centre = host.InverseTransformPoint(set.transform.position);
                _staticBounds.Encapsulate(new Bounds(centre, Vector3.one * (2f * set.Reach)));
                next += written;
                setIndex++;
            }
            for (int i = 0; i < _probes.Count; i++)
            {
                ContactProbe probe = _probes[i];
                if (probe == null) continue;
                wanted++;
                if (next >= capacity)
                {
                    _probeSlots.Add(-1);
                    continue;
                }
                _layout[next] = probe.Properties(host);
                _probeSlots.Add(next);
                _touchGroups.Add(new Vector2Int(next, 1));
                _touchOwners.Add(probe);
                if (probe.Material != null)
                {
                    _groups.Add(new Vector2Int(next, 1));
                    materials.Add(probe.Material);
                }
                next++;
            }
            _droppedSpheres = wanted - next;
            _stage.ClearSpheres(0, capacity);
            if (next > 0)
                _stage.SetSpheres(0, _layout, next);
            _stage.SetTouchGroups(_touchGroups);
            _stage.SetMeshGroups(_groups);
            _stage.SetMeshBounds(_staticBounds);
            if (_renderer != null)
                _renderer.sharedMaterials = materials.ToArray();
            RefreshProblem();
        }

        public void UpdateContact(ContactStage stage, in SimulationFrameContext context)
        {
            if (_layoutDirty)
                Layout();
            ProceduralMeshRenderer host = (ProceduralMeshRenderer)Target;
            Transform hostTransform = host.transform;
            stage.Surface = CurrentSettings;
            int setIndex = 0;
            for (int i = 0; i < _sets.Count; i++)
            {
                ContactSphereSet set = _sets[i];
                if (set == null || !set.isActiveAndEnabled || setIndex >= ContactStage.MaximumSets) continue;
                stage.SetSet(setIndex++, set.SetData(hostTransform));
            }
            Bounds bounds = _staticBounds;
            for (int i = 0; i < _probes.Count && i < _probeSlots.Count; i++)
            {
                int slot = _probeSlots[i];
                ContactProbe probe = _probes[i];
                if (slot < 0 || probe == null) continue;
                Vector3 position = hostTransform.InverseTransformPoint(probe.transform.position);
                stage.SetDrive(slot, position);
                bounds.Encapsulate(new Bounds(position, Vector3.one * (2f * probe.Radius)));
            }
            stage.SetMeshBounds(bounds);
        }

        private void CreateDrawer(ProceduralMeshRenderer host)
        {
            _drawer = new GameObject($"{name} Contact Spheres") { hideFlags = HideFlags.HideAndDontSave };
            _drawer.transform.SetParent(host.transform, false);
            _drawer.layer = host.gameObject.layer;
            _drawer.AddComponent<MeshFilter>().sharedMesh = _stage.SphereMesh;
            _renderer = _drawer.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.On;
        }

        private void DestroyDrawer()
        {
            if (_drawer != null)
            {
                if (Application.isPlaying) Destroy(_drawer);
                else DestroyImmediate(_drawer);
            }
            _drawer = null;
            _renderer = null;
        }

        private static Material FallbackMaterial
        {
            get
            {
                if (_fallbackMaterial != null) return _fallbackMaterial;
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                _fallbackMaterial = new Material(shader) { name = "Contact Spheres (fallback)", hideFlags = HideFlags.HideAndDontSave };
                return _fallbackMaterial;
            }
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (_stage == null)
                RefreshProblem();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            DetachStages();
            _reported = null;
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            settings = ContactSurfaceSettings.Validate(settings);
            capacity = Mathf.Clamp(capacity, 1, ContactStage.MaximumCapacity);
            if (_stage != null && _stage.Capacity != capacity)
            {
                // A new capacity needs a new stage; not from OnValidate, where objects may not be made.
#if UNITY_EDITOR
                UnityEditor.EditorApplication.delayCall += () => { if (this != null) Reattach(); };
#endif
            }
        }

        protected override void RegisterWith(IPathDeformerHost host) =>
            (host as ISimulationStageHost)?.RegisterStageSource(this);

        protected override void UnregisterWith(IPathDeformerHost host) =>
            (host as ISimulationStageHost)?.UnregisterStageSource(this);
    }
}
