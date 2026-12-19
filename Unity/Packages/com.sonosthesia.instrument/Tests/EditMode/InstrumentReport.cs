using System.IO;
using NUnit.Framework;

namespace Sonosthesia.Instrument.Tests
{
    /// <summary>Measurements written where they can be read after a run: <c>Temp/VirtualInstrument/&lt;name&gt;.txt</c> (and the test's output).</summary>
    public static class InstrumentReport
    {
        public const string Folder = "Temp/VirtualInstrument";

        public static void Write(string name, string text)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, name + ".txt"), text);
            TestContext.WriteLine(text);
        }
    }
}
