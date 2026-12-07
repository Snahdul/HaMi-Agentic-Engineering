using HaMi.Agentic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Reflection;

namespace HaMi.Agentic.Tests;

[TestClass]
public sealed class InputValidationContractTests
{
    [TestMethod]
    [Description("IV-AC07/T01: Sealed reference type, only private constructors, exactly one public declared acquisition operation with the agreed signature; no default value instance.")]
    public void ValidatedInput_ConstructionSurface_IsControlled()
    {
        var type = typeof(ValidatedInput);
        Assert.IsTrue(type.IsPublic && type.IsClass && type.IsSealed);
        Assert.AreEqual(typeof(object), type.BaseType,
            "T01's minimal class cannot expose inherited acquisition or mutation methods.");
        Assert.AreEqual(0, type.GetInterfaces().Length,
            "An interface, including an explicit implementation, must not add another regular access path.");
        Assert.AreEqual(0, type.GetNestedTypes(BindingFlags.Public).Length,
            "No publicly accessible nested factory or bypass is part of T01.");
        var constructors = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.IsTrue(constructors.Length > 0);
        Assert.IsTrue(constructors.All(c => c.IsPrivate));
        var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
        Assert.AreEqual(1, methods.Length);
        var create = methods.Single();
        Assert.AreEqual(nameof(ValidatedInput.Create), create.Name);
        Assert.AreEqual(typeof(InputValidationResult), create.ReturnType);
        CollectionAssert.AreEqual(new[] { typeof(InputReceived) }, create.GetParameters().Select(p => p.ParameterType).ToArray());
        Assert.IsFalse(create.IsGenericMethod);
        ValidatedInput? standard = default;
        Assert.IsNull(standard, "A default reference is absence, not an invalid value instance.");
    }

    [TestMethod]
    [Description("IV-AC07/08/T01: Text is a getter-only non-nullable string; no public declared instance fields, alternate properties or mutation/copy methods.")]
    public void ValidatedInput_PublicValueSurface_IsReadOnly()
    {
        var type = typeof(ValidatedInput);
        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
        Assert.AreEqual(1, properties.Length);
        var text = properties.Single();
        Assert.AreEqual(nameof(ValidatedInput.Text), text.Name);
        Assert.AreEqual(typeof(string), text.PropertyType);
        Assert.IsTrue(text.GetMethod?.IsPublic == true && !text.GetMethod.IsStatic);
        Assert.IsNull(text.GetSetMethod(nonPublic: true));
        Assert.AreEqual(0, text.GetIndexParameters().Length);
        Assert.AreEqual(NullabilityState.NotNull, new NullabilityInfoContext().Create(text).ReadState);
        Assert.AreEqual(0, type.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Length);
        Assert.AreEqual(0, type.GetEvents(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Length);
        var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        Assert.AreEqual(1, methods.Length);
        Assert.AreEqual(text.GetMethod, methods.Single());
    }

    [TestMethod]
    [Description("IV-AC11: BlankInput has no public instance payload; native union explicitly distinguishes both alternatives in the consumer assembly.")]
    public void Result_BlankHasNoValue_AndSwitchIsExhaustive()
    {
        var type = typeof(BlankInput);
        Assert.IsTrue(type.IsSealed);
        Assert.AreEqual(0, type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Length);
        Assert.AreEqual(0, type.GetFields(BindingFlags.Public | BindingFlags.Instance).Length);
        InputValidationResult result = new BlankInput();
        Assert.IsTrue(result switch
        {
            ValidatedInput => false,
            BlankInput => true
        });
    }
}
