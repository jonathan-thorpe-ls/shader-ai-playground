using System.IO;
using NUnit.Framework;
using Sonosthesia.Testing;
using UnityEngine;

namespace Sonosthesia.Link.Channels.Tests
{
    /// <summary>
    /// <c>Link/Specs/Channels.md</c> §2 lists the pitched contact schemas of the channels core
    /// under the core's names; that the core's are the plain schemas with a fixed pitch last is
    /// tested there (<c>ChannelSchemaTests</c>).
    /// </summary>
    public sealed class PitchedSchemaSpecificationTests
    {
        [Test]
        public void TheSpecificationListsThePitchedSchemasThisWay()
        {
            string spec = File.ReadAllText(RepositoryPaths.InRepository("Link", "Specs", "Channels.md"));
            StringAssert.Contains("**`pitchedPointer`**, **`pitchedCollision`**, **`pitchedTouch`**", spec);
            StringAssert.Contains("| `pitch` | float | fixed |", spec);
        }
    }
}
