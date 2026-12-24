using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Sonosthesia.Channels;
using Sonosthesia.Instrument.Pitch;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// Many objects that play one instrument, each with a pitch (plan §5.8): the root of a
    /// layout. It holds the definition (pitches, arrangement, templates, channels, colours,
    /// overrides), solves it into slots and makes the scene match: an object is found again by its
    /// identifier, moved and retuned, never destroyed and made again unless its template changed.
    /// <para>
    /// The objects are real objects of the scene, saved in it (D13). In the Editor the layout is
    /// made again when its definition changes (the Inspector, a handle, an undo), in Edit Mode and
    /// in Play Mode; a script calls <see cref="Change"/>. It is never made again by itself when a
    /// scene starts. Selecting it, opening its scene or reloading scripts changes nothing (rule
    /// 6). It has no Update, so it costs nothing in a frame in which it does not change (rule 9).
    /// </para>
    /// </summary>
    [NoAutoStaticsCleanup]
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Sonosthesia/Instrument/Pitched Layout")]
    public sealed class PitchedLayout : MonoBehaviour
    {
        private static readonly Regex InstanceIds = new("\"instanceID\":-?\\d+", RegexOptions.CultureInvariant);

        [SerializeField] private LayoutDefinition definition = new();
        [Tooltip("Where the tunings and scales are found; the package's own if empty in the Editor.")]
        [SerializeField] private PitchLibrary library;
        /// <summary>The definition as it was last made into objects, as a hash, so that only a change makes them again.</summary>
        [SerializeField] [HideInInspector] private uint builtHash;
        /// <summary>The rule <see cref="builtHash"/> was made by; 0 for a layout saved before there was one.</summary>
        [SerializeField] [HideInInspector] private int builtRule;
        /// <summary>The library, prefabs and materials the objects were last made from: the hash cannot hold them.</summary>
        [SerializeField] [HideInInspector] private List<Object> builtAssets = new();

        /// <summary>
        /// The rule by which <see cref="Hash"/> reads a definition. <b>Raise it when a field that
        /// the hash covers is added</b>: a layout saved under another rule is then taken as it was
        /// made, where its hash would otherwise differ and its scene be changed by being opened.
        /// </summary>
        public const int HashRule = 1;

        // A layout saved under another rule: its definition as it was found, compared in memory only.
        [NonSerialized] private bool _adopted;
        [NonSerialized] private uint _adoptedHash;
        [NonSerialized] private List<Object> _adoptedAssets;

        private readonly List<LayoutSlot> _slots = new();
        private readonly List<string> _problems = new();
        private readonly List<PitchedElement> _elements = new();
        private readonly Dictionary<int, PitchedElement> _byId = new();
        private PitchSet _set;

        /// <summary>The factory the Editor gives: it keeps prefabs linked and records for undo. Null in a player.</summary>
        public static IElementFactory EditorFactory;

        /// <summary>Set by the Editor: schedules a rebuild of a layout whose definition changed (a field of the Inspector, an undo, a paste).</summary>
        public static Action<PitchedLayout> EditorRebuildRequest;

        /// <summary>Raised after the layout was made again.</summary>
        public event Action<PitchedLayout> Rebuilt;

        public LayoutDefinition Definition => definition;

        public PitchLibrary Library
        {
            get => library;
            set => library = value;
        }

        /// <summary>The slots as last solved.</summary>
        public IReadOnlyList<LayoutSlot> Slots => _slots;
        /// <summary>What the definition could not do, as last solved.</summary>
        public IReadOnlyList<string> Problems => _problems;
        /// <summary>The pitch set as last solved.</summary>
        public PitchSet PitchSet => _set;
        /// <summary>Raised by one at each rebuild.</summary>
        public int Version { get; private set; }

        /// <summary>Whether the part of the definition in use, or an asset it names, is another than the objects were last made from.</summary>
        public bool NeedsRebuild
        {
            get
            {
                Adopt();
                return Hash(definition) != (IsAdopted ? _adoptedHash : builtHash) || !SameAssets(IsAdopted ? _adoptedAssets : builtAssets);
            }
        }

        private bool IsAdopted => _adopted && builtRule != HashRule;

        /// <summary>A layout saved under another rule of the hash is taken as it was made: compared from here on, and written nowhere.</summary>
        private void Adopt()
        {
            if (_adopted || builtRule == HashRule || builtHash == 0) return;
            _adopted = true;
            _adoptedHash = Hash(definition);
            _adoptedAssets = new List<Object>();
            CollectAssets(_adoptedAssets);
        }

        private void CollectAssets(List<Object> assets)
        {
            assets.Clear();
            assets.Add(library);
            foreach (ElementTemplate template in definition.templates)
            {
                assets.Add(template?.prefab);
                assets.Add(template?.material);
            }
        }

        private bool SameAssets(List<Object> assets)
        {
            if (assets == null || assets.Count != 1 + 2 * definition.templates.Count || assets[0] != library) return false;
            for (int i = 0; i < definition.templates.Count; i++)
            {
                ElementTemplate template = definition.templates[i];
                if (assets[1 + 2 * i] != template?.prefab || assets[2 + 2 * i] != template?.material) return false;
            }
            return true;
        }

        /// <summary>Whether an asset is one the objects were last made from.</summary>
        internal bool WasMadeWith(Object asset) => asset != null && (IsAdopted ? _adoptedAssets : builtAssets).Contains(asset);

        /// <summary>For builders and tests: a definition (kept, not copied) and a library. Call <see cref="Rebuild"/> after.</summary>
        public void Configure(LayoutDefinition layoutDefinition, PitchLibrary pitchLibrary)
        {
            definition = layoutDefinition ?? new LayoutDefinition();
            library = pitchLibrary;
        }

        /// <summary>Works out the slots and problems without touching the scene (for the Inspector and the gizmos).</summary>
        public PitchSet Solve()
        {
            _problems.Clear();
            _set = LayoutSolver.Solve(definition, library, _slots, _problems);
            return _set;
        }

        /// <summary>
        /// Makes the scene match the definition: solves it, makes the slots that have no object,
        /// moves, sizes, retunes and colours every object, and removes those whose slot is gone.
        /// The factory is the Editor's in Edit Mode, else plain calls.
        /// </summary>
        public void Rebuild(IElementFactory factory = null)
        {
            factory ??= !Application.isPlaying && EditorFactory != null ? EditorFactory : RuntimeElementFactory.Instance;
            Solve();
            CollectElements();
            for (int i = 0; i < _slots.Count; i++)
            {
                LayoutSlot slot = _slots[i];
                ElementTemplate template = definition.Template(slot.Template);
                if (_byId.TryGetValue(slot.Id, out PitchedElement element))
                {
                    _byId.Remove(slot.Id);
                    if ((element.Template != (slot.Template ?? "") && element.Template.Length > 0) || !ElementBuilder.IsMadeFrom(element, template))
                    {
                        factory.Destroy(element.gameObject);
                        element = null;
                    }
                }
                if (element == null) element = ElementBuilder.Make(this, template, slot, factory);
                ElementBuilder.Apply(this, element, template, slot, LayoutSolver.ColorOf(slot, definition.colors), factory);
            }
            foreach (PitchedElement orphan in _byId.Values) factory.Destroy(orphan.gameObject);
            _byId.Clear();
            uint hash = Hash(definition);
            if (hash != builtHash || builtRule != HashRule || !SameAssets(builtAssets))
            {
                factory.Record(this);
                builtHash = hash;
                builtRule = HashRule;
                CollectAssets(builtAssets);
            }
            Version++;
            Rebuilt?.Invoke(this);
        }

        /// <summary>
        /// Changes the definition and makes the layout again (plan §5.11, one way in): what a
        /// script or a run-time tool calls while a scene plays. In the Editor, its tools go through
        /// <c>LayoutEditorHooks.Change</c>, which does the same inside one undo step.
        /// </summary>
        public void Change(Action<LayoutDefinition> change, IElementFactory factory = null)
        {
            change?.Invoke(definition);
            Rebuild(factory);
        }

        /// <summary>Takes a whole new definition (a preset, a definition read from JSON) and makes the layout again.</summary>
        public void Replace(LayoutDefinition replacement, IElementFactory factory = null)
        {
            definition = replacement ?? new LayoutDefinition();
            Rebuild(factory);
        }

        /// <summary>
        /// How many slots have an object that is not what the layout would make now, after a
        /// solve: the library, or the layout's own rules, changed since. With
        /// <paramref name="pitchesOnly"/>, those whose pitch, step or label differ. Writes nothing.
        /// </summary>
        public int CountBehind(bool pitchesOnly = false)
        {
            Solve();
            GetElements(_elements);
            Dictionary<int, PitchedElement> found = new();
            foreach (PitchedElement element in _elements)
                if (element.gameObject.activeSelf) found[element.Id] = element;
            int behind = 0;
            foreach (LayoutSlot slot in _slots)
            {
                bool same = found.Remove(slot.Id, out PitchedElement element) &&
                            (pitchesOnly ? !element.DiffersInPitch(slot) : ElementBuilder.Matches(element, definition.Template(slot.Template), slot, LayoutSolver.ColorOf(slot, definition.colors)));
                if (!same) behind++;
            }
            return behind + found.Count;
        }

        /// <summary>The objects of the layout: its children with a <see cref="PitchedElement"/>.</summary>
        public void GetElements(List<PitchedElement> elements)
        {
            elements.Clear();
            for (int i = 0; i < transform.childCount; i++)
                if (transform.GetChild(i).TryGetComponent(out PitchedElement element))
                    elements.Add(element);
        }

        public PitchedElement ElementOf(int id)
        {
            for (int i = 0; i < transform.childCount; i++)
                if (transform.GetChild(i).TryGetComponent(out PitchedElement element) && element.Id == id)
                    return element;
            return null;
        }

        private void CollectElements()
        {
            _byId.Clear();
            GetElements(_elements);
            foreach (PitchedElement element in _elements)
            {
                if (_byId.ContainsKey(element.Id))
                {
                    // Two objects for one slot (a duplicate made by hand): the first stays.
                    (EditorFactory != null && !Application.isPlaying ? EditorFactory : RuntimeElementFactory.Instance).Destroy(element.gameObject);
                    continue;
                }
                _byId[element.Id] = element;
            }
        }

        // ------------------------------------------------------------------ overrides

        /// <summary>Pins a slot where its object is now (a pose override), as a move handle does.</summary>
        public void PinWhereItIs(PitchedElement element)
        {
            SlotOverride entry = definition.OverrideOrNew(element.Id);
            entry.parts |= OverrideParts.Pose;
            entry.position = element.transform.localPosition;
            entry.rotation = element.transform.localRotation;
        }

        /// <summary>Gives a slot a pitch typed by hand.</summary>
        public void OverridePitch(int id, string text)
        {
            SlotOverride entry = definition.OverrideOrNew(id);
            entry.parts |= OverrideParts.Pitch;
            entry.pitch = new TypedPitch(text, entry.pitch?.note ?? 60f);
        }

        /// <summary>Clears every override, or those of some slots.</summary>
        public int ClearOverrides(IEnumerable<int> ids = null)
        {
            if (ids == null)
            {
                int all = definition.overrides.Count;
                definition.overrides.Clear();
                return all;
            }
            int count = 0;
            foreach (int id in ids)
                if (definition.ClearOverride(id)) count++;
            return count;
        }

        // ------------------------------------------------------------------ channels

        /// <summary>The kinds of contact the layout's templates write.</summary>
        public void ContactKinds(out bool touch, out bool collision)
        {
            touch = collision = false;
            foreach (ElementTemplate template in definition.templates)
            {
                if (template == null) continue;
                if (template.IsPrefab)
                {
                    if (ElementBuilder.TryContactOf(template.prefab, out ContactKind kind))
                    {
                        touch |= kind == ContactKind.Touch;
                        collision |= kind == ContactKind.Collision;
                    }
                }
                else
                {
                    touch |= template.contact == ContactKind.Touch;
                    collision |= template.contact == ContactKind.Collision;
                }
            }
        }

        /// <summary>The hub the layout's sources will find: one above the layout, or the scene's default.</summary>
        public ControlChannelHub FindHub()
        {
            ControlChannelHub above = GetComponentInParent<ControlChannelHub>();
            return above != null ? above : ControlChannelHub.SceneDefaultOf(gameObject.scene);
        }

        /// <summary>
        /// The problems of the layout's channels (plan §5.9): a channel that is not declared on the
        /// hub, or is declared with a schema that carries no pitch.
        /// </summary>
        public void CheckChannels(ControlChannelHub hub, List<string> problems)
        {
            ContactKinds(out bool touch, out bool collision);
            if (!touch && !collision) return;
            if (hub == null)
            {
                problems.Add("No channel hub above the layout and no scene default: the elements write nowhere.");
                return;
            }
            if (touch) CheckChannel(hub, definition.channels.touch, ChannelSchemas.PitchedTouchName, problems);
            if (collision) CheckChannel(hub, definition.channels.collision, ChannelSchemas.PitchedCollisionName, problems);
        }

        private static void CheckChannel(ControlChannelHub hub, string name, string schema, List<string> problems)
        {
            if (!ChannelSchema.IsValidChannelName(name?.Trim()))
            {
                problems.Add($"'{name}' is not a channel name a hub takes: letters, digits, '_' and '-', no dot.");
                return;
            }
            foreach (ChannelDeclaration row in hub.Declarations)
            {
                if (row == null || row.name?.Trim() != name) continue;
                if (!ChannelSchemas.TryGet(row.schema, out ChannelSchema declared) ||
                    !declared.TryGetHandle(ChannelSchemas.PitchedFields.Pitch, ChannelFieldType.Float, out _))
                    problems.Add($"The channel '{name}' is declared with schema '{row.schema}', which carries no pitch: declare it as '{schema}'.");
                return;
            }
            problems.Add($"The channel '{name}' is not declared on the hub '{hub.name}': add a row of schema '{schema}'.");
        }

        /// <summary>The hub's rows with those the layout lacks added (of the pitched schemas), or null if none is missing.</summary>
        public List<ChannelDeclaration> WithMissingChannels(ControlChannelHub hub, int maximumStreams = 32)
        {
            if (hub == null) return null;
            ContactKinds(out bool touch, out bool collision);
            List<ChannelDeclaration> rows = new();
            foreach (ChannelDeclaration row in hub.Declarations) rows.Add(row.Clone());
            bool added = false;
            if (touch) added |= AddRow(rows, definition.channels.touch, ChannelSchemas.PitchedTouchName, maximumStreams);
            if (collision) added |= AddRow(rows, definition.channels.collision, ChannelSchemas.PitchedCollisionName, maximumStreams);
            return added ? rows : null;
        }

        private static bool AddRow(List<ChannelDeclaration> rows, string name, string schema, int maximum)
        {
            foreach (ChannelDeclaration row in rows)
                if (row.name?.Trim() == name) return false;
            rows.Add(new ChannelDeclaration(name, schema, "", Mathf.Min(8, maximum), maximum));
            return true;
        }

        // ------------------------------------------------------------------ editing

        /// <summary>What every arrangement uses of a definition; the hash reads this and the block in use.</summary>
        [Serializable]
        private sealed class SharedSettings
        {
            public PitchSetDefinition pitches;
            public ArrangementKind arrangement;
            public OrderSettings order;
            public SizeByPitch sizeByPitch;
            public List<ElementTemplate> templates;
            public string defaultTemplate;
            public List<ClassTemplate> classTemplates;
            public LayoutChannels channels;
            public LayoutColors colors;
            public List<SlotOverride> overrides;
        }

        /// <summary>
        /// A hash of the part of the definition in use (the shared settings and the block of its
        /// arrangement), as JSON without the instance identifiers of the assets it names, which
        /// change between sessions: those are compared by reference. See <see cref="HashRule"/>.
        /// </summary>
        public static uint Hash(LayoutDefinition d)
        {
            uint hash = 2166136261u;
            Add(ref hash, JsonUtility.ToJson(new SharedSettings
            {
                pitches = d.pitches, arrangement = d.arrangement, order = d.order, sizeByPitch = d.sizeByPitch, templates = d.templates,
                defaultTemplate = d.defaultTemplate, classTemplates = d.classTemplates, channels = d.channels, colors = d.colors, overrides = d.overrides,
            }));
            Add(ref hash, JsonUtility.ToJson(d.BlockInUse));
            return hash;
        }

        private static void Add(ref uint hash, string json)
        {
            foreach (char c in InstanceIds.Replace(json, ""))
            {
                hash ^= c;
                hash *= 16777619u;
            }
        }

        private void OnEnable() => Adopt();

        /// <summary>Called when the layout is loaded and whenever a field changes, in Edit Mode and in Play Mode.</summary>
        private void OnValidate()
        {
            if (NeedsRebuild) EditorRebuildRequest?.Invoke(this);
        }

        /// <summary>What the definition gives, as text: for the Inspector's pitch table and the logs.</summary>
        public string Describe(in LayoutSlot slot)
        {
            int octave = definition.pitches.middleCOctave;
            return $"{slot.Label} · {PitchNotation.Describe(slot.Pitch, octave, definition.pitches.referenceA4)}";
        }
    }
}
