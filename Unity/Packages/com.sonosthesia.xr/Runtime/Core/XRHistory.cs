using System;
using System.Collections.Generic;

namespace Sonosthesia.XR
{
    /// <summary>
    /// One change that can be taken back: a hold from grab to release, or a press on the panel. It
    /// keeps the state of its object before and after.
    /// </summary>
    public interface IXRStep
    {
        /// <summary>What was done, in a few words, for the panel: "Move Cube", "bend 70°".</summary>
        string Name { get; }

        /// <summary>False when the object is gone: the step is then passed over.</summary>
        bool IsAlive { get; }

        void Undo();
        void Redo();
    }

    /// <summary>
    /// The steps of a workspace, the oldest forgotten past <see cref="Capacity"/>. In memory, for
    /// the life of the scene. A step whose object is gone is passed over, so an undo always does
    /// something while there is something left to undo.
    /// </summary>
    public sealed class XRHistory
    {
        public const int DefaultCapacity = 50;

        private readonly List<IXRStep> _steps = new();
        private int _done;

        public XRHistory(int capacity = DefaultCapacity) => Capacity = Math.Max(1, capacity);

        public int Capacity { get; }

        /// <summary>How many steps are kept, those undone included.</summary>
        public int Count => _steps.Count;

        /// <summary>Raised after a step is recorded, undone or redone, and when the history is cleared.</summary>
        public event Action Changed;

        /// <summary>The step the next undo takes back, or null.</summary>
        public IXRStep NextUndo
        {
            get
            {
                for (int i = _done - 1; i >= 0; i--)
                    if (_steps[i].IsAlive) return _steps[i];
                return null;
            }
        }

        /// <summary>The step the next redo does again, or null.</summary>
        public IXRStep NextRedo
        {
            get
            {
                for (int i = _done; i < _steps.Count; i++)
                    if (_steps[i].IsAlive) return _steps[i];
                return null;
            }
        }

        /// <summary>Keeps a step that was just done. What was undone before it is forgotten.</summary>
        public void Record(IXRStep step)
        {
            if (step == null) return;
            if (_done < _steps.Count) _steps.RemoveRange(_done, _steps.Count - _done);
            _steps.Add(step);
            if (_steps.Count > Capacity) _steps.RemoveAt(0);
            _done = _steps.Count;
            Changed?.Invoke();
        }

        /// <summary>Takes back the last step whose object is still there; false if there is none.</summary>
        public bool Undo()
        {
            while (_done > 0)
            {
                IXRStep step = _steps[--_done];
                if (!step.IsAlive) continue;
                step.Undo();
                Changed?.Invoke();
                return true;
            }
            return false;
        }

        /// <summary>Does again the next step whose object is still there; false if there is none.</summary>
        public bool Redo()
        {
            while (_done < _steps.Count)
            {
                IXRStep step = _steps[_done++];
                if (!step.IsAlive) continue;
                step.Redo();
                Changed?.Invoke();
                return true;
            }
            return false;
        }

        public void Clear()
        {
            _steps.Clear();
            _done = 0;
            Changed?.Invoke();
        }
    }
}
