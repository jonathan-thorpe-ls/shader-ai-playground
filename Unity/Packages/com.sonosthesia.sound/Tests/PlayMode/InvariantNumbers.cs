// SPDX-License-Identifier: MIT

using System.Globalization;
using NUnit.Framework;

namespace Sonosthesia.Sound.PlayTests
{
    /// <summary>The tests' logs print numbers with a decimal point whatever the machine's language (phase 7, F14).</summary>
    [SetUpFixture]
    public sealed class InvariantNumbers
    {
        CultureInfo _culture;

        [OneTimeSetUp]
        public void Use()
        {
            _culture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        }

        [OneTimeTearDown]
        public void PutBack() => CultureInfo.CurrentCulture = _culture;
    }
}
