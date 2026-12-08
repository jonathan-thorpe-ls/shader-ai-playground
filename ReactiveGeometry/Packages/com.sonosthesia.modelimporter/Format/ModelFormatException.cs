using System;

namespace Sonosthesia.ModelImporter.Format
{
    /// <summary>The file is not a model this importer accepts. The message says why.</summary>
    public sealed class ModelFormatException : Exception
    {
        public ModelFormatException(string message)
            : base(message)
        {
        }

        public ModelFormatException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
