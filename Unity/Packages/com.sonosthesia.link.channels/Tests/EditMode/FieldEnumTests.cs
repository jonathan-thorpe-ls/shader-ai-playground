using System;
using System.Linq;
using NUnit.Framework;
using Sonosthesia.Channels;
using Sonosthesia.Link.Graph;

namespace Sonosthesia.Link.Channels.Tests
{
    /// <summary>
    /// The types and modes of a field are numbered three times: by Control Channels, by the
    /// protocol and by the graph engine, which know nothing of each other. The bridges cast one to
    /// the other, so a name must be the same number in each.
    /// </summary>
    public sealed class FieldEnumTests
    {
        private static string[] Of<T>() where T : Enum =>
            Enum.GetValues(typeof(T)).Cast<T>().Select(v => $"{Convert.ToByte(v)} {v.ToString().Replace("Colour", "Color")}").ToArray();

        [Test]
        public void TheTypesOfAFieldAreNumberedAlike()
        {
            Assert.That(Of<LinkFieldType>(), Is.EqualTo(Of<ChannelFieldType>()));
            Assert.That(Of<LinkGraphType>(), Is.EqualTo(Of<ChannelFieldType>()));
        }

        [Test]
        public void TheModesOfAFieldAreNumberedAlike()
        {
            Assert.That(Of<LinkFieldMode>(), Is.EqualTo(Of<ChannelFieldMode>()));
            Assert.That(Of<LinkGraphMode>(), Is.EqualTo(Of<ChannelFieldMode>()));
        }
    }
}
