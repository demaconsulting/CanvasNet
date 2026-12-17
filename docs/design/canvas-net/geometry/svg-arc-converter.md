### SvgArcConverter

![Geometry Structure](GeometryView.svg)

The `SvgArcConverter` class is a software unit in the `Geometry` subsystem. It converts
SVG-style endpoint-parameterized elliptical arcs into one or more cubic Bezier curves, following
the SVG 1.1 Appendix F "Elliptical arc implementation notes" algorithm.

#### Purpose

`PathBuilder.ArcTo` always stores the raw SVG arc parameters supplied by the caller, without
pre-inspecting or pre-converting them (see *Path Unit Design*, `path.md`). `SvgArcConverter` is
the only place in the `Geometry` namespace responsible for SVG-spec fidelity, including its
documented degenerate cases, so a consumer that never needs Bezier segments (for example, a
hit-testing implementation with its own arc math) never pays for the conversion; conversion
happens lazily, only when a consumer actually calls `ToBeziers`.

#### Data Model

`SvgArcConverter` is a stateless static class with no instance fields and no supporting types of
its own - both the input (a `Vector2 start`, `Vector2 radius`, `float rotationDegrees`, two
`bool` flags, and a `Vector2 end`) and output (a caller-supplied
`IList<(Vector2 Control1, Vector2 Control2, Vector2 End)> output` collection of cubic Bezier
segments) are plain BCL/tuple types. There is no other data model to document.

#### Key Methods

##### ToBeziers(...)

Signature:

```csharp
ToBeziers(Vector2 start, Vector2 radius, float rotationDegrees, bool largeArc, bool sweep,
    Vector2 end, IList<(Vector2 Control1, Vector2 Control2, Vector2 End)> output)
```

Converts the described SVG-style elliptical arc into a sequence of cubic Bezier segments,
appended to `output` as `(Control1, Control2, End)` tuples in end-to-end order, so a caller
building a continuous polyline/curve chain never needs to re-derive the implicit start point of
each segment (it is the previous segment's `End`, or `start` for the first).

**Architectural decision: `IList<...> output` parameter, not a return list.** As with
`BezierFlattening`, `ToBeziers` writes into a caller-supplied output collection rather than
allocating and returning a fresh list, for the same allocation-conscious, hot-loop-friendly
reason.

**Algorithm** (SVG 1.1 Appendix F, endpoint-to-center parameterization):

1. If `start == end`, emit nothing (per spec, a zero-length arc is not rendered).
2. If either radius component is zero, emit exactly one synthetic straight-line-equivalent cubic
   Bezier, with control points at one-third and two-thirds along the `start`-`end` chord (see the
   degenerate-case decision below).
3. Otherwise, apply the spec's out-of-range radius correction (the Lambda scale-factor formula:
   if the requested radii are too small to reach between `start` and `end` at all, both are
   scaled up by the same factor, `sqrt(lambda)`, so a valid ellipse exists), compute the center
   parameterization (`cx`, `cy`, `theta1`, `deltaTheta`), split `deltaTheta` into sub-arcs of at
   most 90 degrees each, and convert each sub-arc to a cubic Bezier via the standard
   `kappa = 4/3 * tan(delta/4)` control-point-distance formula, expressed on the unit circle then
   mapped through the ellipse's radii, x-axis rotation, and center offset.

**Architectural decision: the conversion is computed in double precision**, from the `float`
inputs to the `float` outputs. For a half ellipse (the chord is a diameter, as for the
semicircles of a pie chart or the caps of a cylinder) the numerator of the center is the
difference of two equal products; in single precision its rounding (a few units of 1e-7, and a
different value where a processor fuses a multiply and an add) becomes, after the square root, a
center offset of up to a few thousandths of the radius, a visible shift of the arc that differs
between processors. In double precision the same error is about 1e-8 of that. A `lambda` within
a millionth below one (`HalfEllipseSlack`: the rounding of the single-precision coordinates of a
caller) counts as one and scales the radii by `sqrt(lambda)`, so a half ellipse built from
rounded coordinates has its center on the chord whatever the scale it was computed at; likewise
a sweep within a millionth of a quarter turn above a whole number of quarter turns
(`QuarterTurnSlack`) does not take another segment, so a half ellipse is always two segments.

**Architectural decision: the final segment's `End` is forced to exactly the caller-supplied
`end` parameter**, rather than the value obtained by evaluating trigonometric functions at the
target angle. This avoids residual floating-point drift between the computed end angle's
position and the caller's own exact `end` value, so a caller chaining segments into a continuous
curve/polyline always lands exactly on the requested end point.

**Architectural decision: zero-radius degenerate case emits a synthetic straight-line-equivalent
cubic**, per the SVG specification's own definition of this case as "treated as a straight line".
A synthetic cubic whose controls lie exactly on the chord reproduces a straight line precisely,
while keeping this unit's output contract uniform (always cubic Bezier segments) for every
caller, rather than requiring every consumer to special-case a line-segment result type.

`ToBeziers` never throws for any SVG-valid input, including out-of-range radii (corrected per the
specification) and all four `largeArc`/`sweep` flag combinations. The out-of-range radius
correction (Step 3 above) is exercised specifically by a regression test using radii smaller than
the `start`-`end` chord distance, which forces the `lambda > 1` scale-up path and verifies the
resulting Bezier chain both reaches the declared `end` point and follows the corrected
(scaled-up), not the originally requested, ellipse geometry.

#### Error Handling

`ToBeziers` performs no argument validation and never throws; every documented degenerate case
(zero-length arc, zero radius) is handled by producing a geometrically sensible result rather
than raising an exception, per this unit's contract.

#### Dependencies

`SvgArcConverter` depends only on `System.Numerics.Vector2` (in-box BCL type, no new NuGet
package) and `System.Math`/`System.MathF`/`System.Collections.Generic.IList<T>` from the .NET Base Class
Library.

#### Callers

`SvgArcConverter` is a public API entry point, invoked externally by consumers of the CanvasNet
package. It is also invoked internally by `Path.GetBounds`, to convert any `ArcTo` command to
cubic Bezier segments before applying either bounds mode - see *Path Unit Design* (`path.md`).
`SvgArcConverter` has no dependency on `Path`, `Rect`, or `BezierFlattening`.
