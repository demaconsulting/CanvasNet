using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using DemaConsulting.CanvasNet.Svg.Model;

namespace DemaConsulting.CanvasNet.Svg.Tests.Model;

/// <summary>
///     Tests of the shape of the published surface of the document model: what is public, what stays internal, and that the
///     public records are immutable values. They read the assembly through reflection, so a type that is published or hidden by
///     mistake fails here as well as against the API baseline.
/// </summary>
public class SvgPublicSurfaceTests
{
    /// <summary>The assembly that holds the model.</summary>
    private static readonly Assembly ModelAssembly = typeof(SvgDocument).Assembly;

    /// <summary>The namespace of the public model.</summary>
    private const string ModelNamespace = "DemaConsulting.CanvasNet.Svg.Model";

    /// <summary>Gets the public types of the model namespace.</summary>
    /// <returns>The exported types of <c>DemaConsulting.CanvasNet.Svg.Model</c>.</returns>
    private static List<Type> PublicModelTypes() =>
        [.. ModelAssembly.GetExportedTypes().Where(type => type.Namespace == ModelNamespace)];

    /// <summary>Proves that the model is published and is not marked experimental or obsolete.</summary>
    [Fact]
    public void SvgPublicSurface_ModelNamespace_IsPublishedAndNotExperimental()
    {
        // Act
        var types = PublicModelTypes();

        // Assert: the document, the nodes, the values, the style, and the path data are all public
        Assert.True(types.Count >= 100);
        foreach (var expected in new[]
                 {
                     typeof(SvgDocument), typeof(SvgRoot), typeof(SvgGroup), typeof(SvgRect), typeof(SvgPath), typeof(SvgText),
                     typeof(SvgMarker), typeof(SvgLinearGradient), typeof(SvgFilter), typeof(SvgStyle), typeof(SvgLength),
                     typeof(SvgPathData), typeof(SvgFactory), typeof(SvgPathBuilder),
                 })
        {
            Assert.Contains(expected, types);
        }

        // Assert: nothing is flagged as a preview, an experiment, or an obsolete API
        Assert.DoesNotContain(types, type => type.GetCustomAttribute<ExperimentalAttribute>() is not null);
        Assert.DoesNotContain(types, type => type.GetCustomAttribute<ObsoleteAttribute>() is not null);
    }

    /// <summary>Proves that the reader, the binder, the renderer, the style pool of the reader, and the side table stay internal.</summary>
    [Theory]
    [InlineData("DemaConsulting.CanvasNet.Svg.Model.SvgNotes")]
    [InlineData("DemaConsulting.CanvasNet.Svg.Model.SvgNodeNotes")]
    [InlineData("DemaConsulting.CanvasNet.Svg.Model.SvgPositionBindings")]
    [InlineData("DemaConsulting.CanvasNet.Svg.Model.SvgKeywords")]
    [InlineData("DemaConsulting.CanvasNet.Svg.Model.SvgList`1")]
    [InlineData("DemaConsulting.CanvasNet.Svg.Model.SvgStylePool")]
    [InlineData("DemaConsulting.CanvasNet.Svg.Model.SvgSharedStyles")]
    [InlineData("DemaConsulting.CanvasNet.Svg.Model.SvgStyleShareCache")]
    [InlineData("DemaConsulting.CanvasNet.Svg.Serialization.SvgReadLimits")]
    [InlineData("DemaConsulting.CanvasNet.Svg.Serialization.SvgReader")]
    [InlineData("DemaConsulting.CanvasNet.Svg.Serialization.SvgWriter")]
    [InlineData("DemaConsulting.CanvasNet.Svg.Serialization.SvgBinder")]
    [InlineData("DemaConsulting.CanvasNet.Svg.Serialization.SvgStyleBuilder")]
    [InlineData("DemaConsulting.CanvasNet.Svg.Serialization.SvgLimits")]
    [InlineData("DemaConsulting.CanvasNet.Svg.ModelRenderer.SvgModelRenderer")]
    [InlineData("DemaConsulting.CanvasNet.Svg.ModelRenderer.SvgRenderSupport")]
    public void SvgPublicSurface_Internals_StayInternal(string typeName)
    {
        // Act
        var type = ModelAssembly.GetType(typeName, throwOnError: false);

        // Assert: the type exists in the assembly and is not visible outside it
        Assert.NotNull(type);
        Assert.False(type.IsVisible);
    }

    /// <summary>Proves that no public type of the model exposes a field or a setter, so every record is an immutable value.</summary>
    [Fact]
    public void SvgPublicSurface_ModelTypes_AreImmutableValues()
    {
        // Act
        var mutable = new List<string>();
        foreach (var type in PublicModelTypes().Where(type => !type.IsEnum && !type.IsAbstract || type.IsAbstract && !type.IsSealed))
        {
            mutable.AddRange(type.GetFields(BindingFlags.Public | BindingFlags.Instance).Select(field => $"{type.Name}.{field.Name}"));
            mutable.AddRange(
                type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(property => property.SetMethod is { IsPublic: true } setter && !IsInitOnly(setter))
                    .Select(property => $"{type.Name}.{property.Name}"));
        }

        // Assert: a set accessor is only ever an init accessor, so a value cannot change once it is built
        Assert.Empty(mutable);
    }

    /// <summary>Proves that every node of the model is a sealed record or an abstract base, and that the style and the nodes are records.</summary>
    [Fact]
    public void SvgPublicSurface_NodeTypes_AreSealedOrAbstractRecords()
    {
        // Act
        var nodes = PublicModelTypes().Where(type => typeof(SvgNode).IsAssignableFrom(type)).ToList();

        // Assert: a concrete node cannot be derived from, so a renderer knows every kind of node there is
        Assert.NotEmpty(nodes);
        Assert.All(nodes, type => Assert.True(type.IsSealed || type.IsAbstract, type.Name));
        Assert.All(nodes, type => Assert.NotNull(type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)));
        Assert.All(
            nodes.Where(type => type.IsAbstract),
            type => Assert.DoesNotContain(type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic), ctor => ctor.GetParameters().Length == 0 && (ctor.IsPublic || ctor.IsFamily)));
    }

    /// <summary>Tells whether a set accessor is an init accessor.</summary>
    /// <param name="setter">The set accessor.</param>
    /// <returns><see langword="true"/> for an <c>init</c> accessor.</returns>
    private static bool IsInitOnly(MethodInfo setter) =>
        setter.ReturnParameter.GetRequiredCustomModifiers().Any(modifier => modifier == typeof(System.Runtime.CompilerServices.IsExternalInit));
}
