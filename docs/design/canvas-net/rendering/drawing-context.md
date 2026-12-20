### DrawingContext Unit Design

The `DrawingContext` class is the sole stateful unit in the `Rendering` subsystem. It wraps a
`Canvas.Surface` and owns an affine transform stack that is baked into every fill or stroke.

#### Purpose

`DrawingContext` provides a transform-aware drawing surface: callers push and pop a current 2D affine
transform (`Translate`/`RotateDegrees`/`Save`/`Restore`), and every fill/stroke call bakes that
transform into the geometry (and, for gradient fills, into the paint's coordinate mapping) before
dispatching to the lower-level `Drawing` pipeline. It is a thin wrapper around a caller-owned
`Canvas.Surface`, not an owner of the surface's lifetime.

#### Data Model

- `_current` — a `System.Numerics.Matrix3x2` field holding the current affine transform,
  initialized to the identity.
- A `Stack<Matrix3x2>` field used for `Save`/`Restore` bookkeeping.
- `CurrentTransform` — a read-only property exposing `_current`.
- A non-owning reference to the wrapped `Canvas.Surface` passed to the constructor.

#### Key Methods

##### Responsibilities

- Own the current 2D affine transform as a `System.Numerics.Matrix3x2` field `_current`,
  initialized to the identity.
- Own a `Stack<Matrix3x2>` for `Save` / `Restore` bookkeeping.
- Expose `Translate(float x, float y)` and `RotateDegrees(float)` mutators that prepend the operation
  to `_current` (`_current = newOp * _current`) matching HTML5 canvas / Skia semantics.
- Expose `CurrentTransform` as a read-only property.
- Expose `Clear(Rgba32 color)` as a thin, transform-independent passthrough directly to
  `Canvas.Surface.Clear(Rgba32)` — unlike every fill/stroke member below, `Clear` bakes in no
  `CurrentTransform` at all, because clearing the whole surface to a constant color has no
  geometry to transform.
- Expose `FillPath(Path, Rgba32)` and `StrokePath(Path, StrokeStyle, Rgba32)` that first bake
  `CurrentTransform` into the path (short-circuited when it is the identity), then dispatch to
  `Drawing.PathFiller.Fill` / `Drawing.PathStroker.Stroke` on the wrapped `Surface`.
- Expose `FillPath(Path, Gradient, FillRule)`, which bakes `CurrentTransform` into the path the
  same way, and additionally folds `CurrentTransform` into the `Gradient` paint's own coordinate
  mapping via `Gradient.WithTransform` (short-circuited when `CurrentTransform` is the identity,
  matching the path's own short-circuit) before dispatching to `Drawing.PathFiller.Fill(Surface,
  Path, Gradient, FillRule, float)`. Composing the transform into both the path and the gradient
  is what keeps a gradient visually anchored to the shape it paints under a translated or rotated
  DrawingContext, instead of the gradient remaining fixed in the shape's old, untransformed local frame.

##### Byte-identical no-transform guarantee

When `CurrentTransform` is the identity, `FillPath` and `StrokePath` skip the `Path.Transform`
call entirely and pass the original `Path` reference straight to the drawing pipeline; the
gradient-paint `FillPath` overload likewise skips `Gradient.WithTransform` and passes the original
`Gradient` reference straight through. This preserves the exact bit pattern of pre-existing
renders when callers adopt the wrapper.

##### Surface Ownership

`DrawingContext` holds a non-owning reference to the `Canvas.Surface` passed to its constructor: it never
calls `Surface.Dispose()` and does not itself implement `IDisposable`. The caller that
constructed the `Surface` remains solely responsible for disposing it, once both the `DrawingContext` and
the `Surface` are no longer needed. This is a deliberate design choice — `DrawingContext` is a thin,
transform-aware wrapper around a `Surface` a caller already owns, not an owner of that surface's
lifetime.

#### Error Handling

- The constructor throws `ArgumentNullException` on a null `Surface`.
- `FillPath` / `StrokePath` throw `ArgumentNullException` on a null `Path`, `Gradient`, or
  `StrokeStyle`.
- `FillPath` throws `ArgumentOutOfRangeException` on an undefined `FillRule`.
- `Restore` throws `InvalidOperationException` when the stack is empty.

#### Dependencies

`DrawingContext` depends on the `Canvas` (pixel-buffer) subsystem's `Surface` and `Rgba32` units, the
`Geometry` subsystem's `Path` unit, and the `Drawing` subsystem's `PathFiller`, `PathStroker`,
`Gradient`, `FillRule`, and `StrokeStyle` units, plus `System.Numerics.Matrix3x2` from the .NET
Base Class Library.

#### Callers

`DrawingContext` is a public API entry point, invoked directly by consumers of the CanvasNet package.
Within this repository, it is additionally used internally by the `Shapes` and `TextRenderer`
units of this same `Rendering` subsystem (see *Shapes Unit Design*, `shapes.md`, and
*TextRenderer Unit Design*, `text-renderer.md`).
