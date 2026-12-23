using System;
using System.Collections.Generic;
using Sonosthesia.Xas;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Sonosthesia.Signals.Xas
{
    /// <summary>
    /// The requests a graph makes in one namespace: the graph inputs whose
    /// names are <c>&lt;namespace&gt;:...</c>, parsed. The track mixer builds
    /// its schema from one; the clip Inspector uses one to show what a file
    /// can and cannot answer.
    /// </summary>
    public sealed class Xas2RequestSet
    {
        private readonly List<Xas2Request> _requests = new();
        private readonly List<ControlInputDescriptor> _schema = new();
        private ControlInputDescriptor[] _schemaArray = Array.Empty<ControlInputDescriptor>();

        public string Namespace { get; set; } = Xas2Request.DefaultNamespace;
        public int Count => _requests.Count;
        public int EventCount { get; private set; }
        public Xas2Request Request(int index) => _requests[index];
        public ControlInputDescriptor Descriptor(int index) => _schema[index];
        /// <summary>One entry per request, named as the graph input it answers.</summary>
        public ReadOnlySpan<ControlInputDescriptor> Schema => _schemaArray;

        public void Clear()
        {
            _requests.Clear();
            _schema.Clear();
            _schemaArray = Array.Empty<ControlInputDescriptor>();
            EventCount = 0;
        }

        /// <summary>
        /// Adds a graph input if it is a request in this namespace. False
        /// with no problem when it is not; false with a problem when it is
        /// but cannot be read or does not fit the input.
        /// </summary>
        public bool TryAdd(in ControlGraphInput input, out string problem)
        {
            problem = null;
            if (!ControlRequestName.IsIn(input.Name, Namespace))
                return false;
            if (!Xas2Request.TryParse(input.Name, out Xas2Request request, out problem))
                return false;
            if (request.Kind != input.Kind)
            {
                problem = $"'{input.Name}' is {(request.Kind == ControlSignalKind.Event ? "an event" : "a continuous")} request, but the graph input is {input.Kind}.";
                return false;
            }
            if (input.Kind == ControlSignalKind.Event && input.ValueType != ControlValueType.Float)
            {
                problem = $"'{input.Name}' carries a Float; the graph input is {ControlValueTypes.NameOf(input.ValueType)}.";
                return false;
            }
            _requests.Add(request);
            _schema.Add(new ControlInputDescriptor(input.Name, input.Kind, input.ValueType));
            _schemaArray = _schema.ToArray();
            if (request.Kind == ControlSignalKind.Event)
                EventCount++;
            return true;
        }

        /// <summary>Adds every request of a graph; problems are appended.</summary>
        public void AddGraph(CompiledControlGraph graph, List<string> problems)
        {
            if (graph == null)
                return;
            for (int index = 0; index < graph.InputCount; index++)
                if (!TryAdd(graph.GetInput(index), out string problem) && problem != null)
                    problems?.Add(problem);
        }

        /// <summary>
        /// Binds every request to a file. An entry is null when the file
        /// cannot answer the request; the reason is appended to
        /// <paramref name="problems"/> (and warnings to <paramref name="warnings"/>).
        /// </summary>
        public Xas2Sampler[] Bind(Xas2File file, Xas2ClipRange range, List<string> problems, List<string> warnings = null)
        {
            var samplers = new Xas2Sampler[_requests.Count];
            for (int index = 0; index < samplers.Length; index++)
            {
                try
                {
                    samplers[index] = Xas2Sampler.Create(_requests[index], _schema[index].ValueType, file, range,
                        out string problem);
                    if (samplers[index] == null)
                        problems?.Add($"'{_schema[index].Name}': {problem}");
                    else if (samplers[index].Warning != null)
                        warnings?.Add(samplers[index].Warning);
                }
                catch (System.Exception exception) when (exception is System.IO.InvalidDataException || exception is System.IndexOutOfRangeException)
                {
                    // A stream that cannot be decoded: report it like any other problem.
                    samplers[index] = null;
                    problems?.Add($"'{_schema[index].Name}': {exception.Message}");
                }
            }
            return samplers;
        }
    }
}
