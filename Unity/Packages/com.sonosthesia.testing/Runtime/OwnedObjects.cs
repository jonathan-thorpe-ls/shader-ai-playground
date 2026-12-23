using System.Collections.Generic;
using UnityEngine;

namespace Sonosthesia.Testing
{
    /// <summary>
    /// What a test makes in the scene or in memory and destroys in its tear-down, whether it
    /// passed or not. What was destroyed meanwhile is passed over.
    /// </summary>
    public sealed class OwnedObjects
    {
        private readonly List<Object> _objects = new();

        /// <summary>Gives the object back, so that it can be made and added in one line.</summary>
        public T Add<T>(T made) where T : Object
        {
            _objects.Add(made);
            return made;
        }

        public void DestroyAll()
        {
            foreach (Object made in _objects)
                if (made != null)
                    Object.DestroyImmediate(made);
            _objects.Clear();
        }
    }
}
