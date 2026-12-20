using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Sonosthesia.Channels;
using Sonosthesia.Instrument.Pitch;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// Many objects that play one instrument, each with a pitch (plan §5.8): the root of a
    /// layout. It holds the definition (pitches, arrangement, templates, channels, colours,
    /// overrides), solves it into slots and makes the scene match: an object is found again by its
    /// identifier, moved and retuned, never destroyed and made again unless its template changed.
    /// <para>
    /// The objects are real objects of the scene, saved in it (D13). In Edit Mode the layout is
    /// made again when its definition changes (the Inspector, a handle, an undo); in a player when
    /// <see cref="Rebuild"/> is called, and never by itself when a scene starts. Selecting it,
    /// opening its scene or reloading scripts changes nothing (rule 6). It has no Update, so it
    /// costs nothing in a frame in which it does not change (rule 9).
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

        private readonly List<LayoutSlot> _slots = new();
        private readonly List<string> _problems = new();
        private readonly List<PitchedElement> _elements = new();
        private readonly Dictionary<int, PitchedElement> _byId = new();
        private PitchSet _set;

        /// <summary>The factory the Editor gives: it keeps prefabs linked and records for undo. Null in a player.</summary>
        public static IElementFactory EditorFactory;

        /// <summary>Set by the Editor: schedules a rebuild of a layout whose definition changed outside the Inspector (an undo, a paste).</summary>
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

        public bool NeedsRebuild => Hash(definition) != builtHash;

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
                    if ((element.Template != (slot.Template ?? "") && element.Template.Length > 0) || element.MadeFrom != ElementBuilder.MadeFrom(template))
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
            if (hash != builtHash)
            {
                factory.Record(this);
                builtHash = hash;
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

        /// <summary>A hash of the definition's JSON without the instance identifiers of the assets it names, which change between sessions.</summary>
        public static uint Hash(LayoutDefinition d)
        {
            string json = InstanceIds.Replace(JsonUtility.ToJson(d), "");
            uint hash = 2166136261u;
            foreach (char c in json)
            {
                hash ^= c;
                hash *= 16777619u;
            }
            return hash;
        }

        private void OnValidate()
        {
            if (!Application.isPlaying && NeedsRebuild) EditorRebuildRequest?.Invoke(this);
        }

        /// <summary>What the definition gives, as text: for the Inspector's pitch table and the logs.</summary>
        public string Describe(in LayoutSlot slot)
        {
            int octave = definition.pitches.middleCOctave;
            return $"{slot.Label} · {PitchNotation.Describe(slot.Pitch, octave, definition.pitches.referenceA4)}";
        }
    }
}
