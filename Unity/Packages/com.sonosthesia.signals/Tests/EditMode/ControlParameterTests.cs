using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

namespace Sonosthesia.Signals.Tests
{
    /// <summary>
    /// The named parameters of every operation: the index the executor reads each one by is the
    /// one its signature declares, and its type is one a node option can have.
    /// </summary>
    public sealed class ControlParameterTests
    {
        private static ControlOpSignature Signature(ControlOpcode opcode)
        {
            int count = ControlOpSignatures.HasCount(opcode) ? 2 : 0;
            for (int type = ControlValueType.Float; ControlValueTypes.TryGet(type, out _); type++)
                if (ControlOpSignatures.TryCreate(opcode, type, count, ReadOnlySpan<float>.Empty, out ControlOpSignature signature, out _))
                    return signature;
            return null;
        }

        private static IEnumerable<ControlOpSignature> Signatures() =>
            Enum.GetValues(typeof(ControlOpcode)).Cast<ControlOpcode>().Select(Signature).Where(s => s != null);

        [Test]
        public void EveryParameterHasAnIndexOfItsName()
        {
            var problems = new List<string>();
            int checkedCount = 0;
            foreach (ControlOpSignature signature in Signatures())
            for (int index = 0; index < signature.Parameters.Count; index++)
            {
                string name = signature.Opcode + signature.Parameters[index].Name.Replace(" ", string.Empty);
                FieldInfo field = typeof(ControlOpSignatures).GetField(name, BindingFlags.Public | BindingFlags.Static);
                if (field == null)
                    problems.Add($"{name} is missing");
                else if ((int)field.GetRawConstantValue() != index)
                    problems.Add($"{name} is {field.GetRawConstantValue()}, declared at {index}");
                checkedCount++;
            }
            Assert.That(problems, Is.Empty);
            Assert.That(checkedCount, Is.GreaterThan(70));
        }

        [Test]
        public void EveryDefaultIsAValueOfItsType()
        {
            foreach (ControlOpSignature signature in Signatures())
            foreach (ControlParameterSpec parameter in signature.Parameters)
            {
                string where = $"{signature.Opcode} {parameter.Name}";
                Assert.That(parameter.TypedDefault.GetType(), Is.EqualTo(parameter.Type), where);
                Assert.That(parameter.Accepts(parameter.Default), Is.True, where);
            }
        }

        [TestCase(5f), TestCase(-1f), TestCase(256f), TestCase(0.5f)]
        public void ANumberThatIsNoValueOfTheEnumIsRefused(float curve)
        {
            Assert.That(ControlOpSignatures.TryCreate(ControlOpcode.RampTo, ControlValueType.Float, 0,
                new[] { curve }, out _, out string error), Is.False);
            Assert.That(error, Does.Contain("Curve").And.Contain(nameof(ControlEaseCurve)));
        }

        [Test]
        public void EveryValueOfAnEnumIsAccepted()
        {
            foreach (ControlEaseCurve curve in Enum.GetValues(typeof(ControlEaseCurve)))
                Assert.That(ControlOpSignatures.TryCreate(ControlOpcode.RampTo, ControlValueType.Float, 0,
                    new[] { (float)curve }, out _, out string error), Is.True, error);
        }
    }
}
