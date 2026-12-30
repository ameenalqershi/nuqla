import 'dart:typed_data';
import 'dart:ui';

/// A canvas that draws the shapes of the exported screens in the colours of the glass look.
class SkinCanvas implements Canvas {
  SkinCanvas(this.raw, this._dressed, {this.shine});

  /// The canvas underneath, for what is already in the right colours.
  final Canvas raw;
  final Color Function(Color) _dressed;

  /// Turns the colours of what is drawn with a gradient.
  final ColorFilter? shine;

  Paint _on(Paint paint) {
    if (paint.shader != null) return shine == null ? paint : (Paint.from(paint)..colorFilter = shine);
    final color = _dressed(paint.color);
    return color == paint.color ? paint : (Paint.from(paint)..color = color);
  }

  @override
  void drawCircle(Offset c, double radius, Paint paint) => raw.drawCircle(c, radius, _on(paint));
  @override
  void drawPath(Path path, Paint paint) => raw.drawPath(path, _on(paint));
  @override
  void drawRect(Rect rect, Paint paint) => raw.drawRect(rect, _on(paint));
  @override
  void drawRRect(RRect rrect, Paint paint) => raw.drawRRect(rrect, _on(paint));
  @override
  void drawDRRect(RRect outer, RRect inner, Paint paint) => raw.drawDRRect(outer, inner, _on(paint));
  @override
  void drawRSuperellipse(RSuperellipse shape, Paint paint) => raw.drawRSuperellipse(shape, _on(paint));
  @override
  void drawOval(Rect rect, Paint paint) => raw.drawOval(rect, _on(paint));
  @override
  void drawLine(Offset p1, Offset p2, Paint paint) => raw.drawLine(p1, p2, _on(paint));
  @override
  void drawArc(Rect rect, double startAngle, double sweepAngle, bool useCenter, Paint paint) =>
      raw.drawArc(rect, startAngle, sweepAngle, useCenter, _on(paint));
  @override
  void drawPaint(Paint paint) => raw.drawPaint(_on(paint));
  @override
  void drawColor(Color color, BlendMode blendMode) => raw.drawColor(_dressed(color), blendMode);
  @override
  void drawPoints(PointMode pointMode, List<Offset> points, Paint paint) =>
      raw.drawPoints(pointMode, points, _on(paint));
  @override
  void drawRawPoints(PointMode pointMode, Float32List points, Paint paint) =>
      raw.drawRawPoints(pointMode, points, _on(paint));

  // The rest has no colour of the design in it.
  @override
  void drawImage(Image image, Offset offset, Paint paint) => raw.drawImage(image, offset, paint);
  @override
  void drawImageRect(Image image, Rect src, Rect dst, Paint paint) => raw.drawImageRect(image, src, dst, paint);
  @override
  void drawImageNine(Image image, Rect center, Rect dst, Paint paint) => raw.drawImageNine(image, center, dst, paint);
  @override
  void drawPicture(Picture picture) => raw.drawPicture(picture);
  @override
  void drawParagraph(Paragraph paragraph, Offset offset) => raw.drawParagraph(paragraph, offset);
  @override
  void drawVertices(Vertices vertices, BlendMode blendMode, Paint paint) =>
      raw.drawVertices(vertices, blendMode, paint);
  @override
  void drawAtlas(
    Image atlas,
    List<RSTransform> transforms,
    List<Rect> rects,
    List<Color>? colors,
    BlendMode? blendMode,
    Rect? cullRect,
    Paint paint,
  ) => raw.drawAtlas(atlas, transforms, rects, colors, blendMode, cullRect, paint);
  @override
  void drawRawAtlas(
    Image atlas,
    Float32List rstTransforms,
    Float32List rects,
    Int32List? colors,
    BlendMode? blendMode,
    Rect? cullRect,
    Paint paint,
  ) => raw.drawRawAtlas(atlas, rstTransforms, rects, colors, blendMode, cullRect, paint);
  @override
  void drawShadow(Path path, Color color, double elevation, bool transparentOccluder) =>
      raw.drawShadow(path, color, elevation, transparentOccluder);

  @override
  void save() => raw.save();
  @override
  void saveLayer(Rect? bounds, Paint paint) => raw.saveLayer(bounds, paint);
  @override
  void restore() => raw.restore();
  @override
  void restoreToCount(int count) => raw.restoreToCount(count);
  @override
  int getSaveCount() => raw.getSaveCount();
  @override
  void translate(double dx, double dy) => raw.translate(dx, dy);
  @override
  void scale(double sx, [double? sy]) => raw.scale(sx, sy);
  @override
  void rotate(double radians) => raw.rotate(radians);
  @override
  void skew(double sx, double sy) => raw.skew(sx, sy);
  @override
  void transform(Float64List matrix4) => raw.transform(matrix4);
  @override
  Float64List getTransform() => raw.getTransform();
  @override
  void clipRect(Rect rect, {ClipOp clipOp = ClipOp.intersect, bool doAntiAlias = true}) =>
      raw.clipRect(rect, clipOp: clipOp, doAntiAlias: doAntiAlias);
  @override
  void clipRRect(RRect rrect, {bool doAntiAlias = true}) => raw.clipRRect(rrect, doAntiAlias: doAntiAlias);
  @override
  void clipRSuperellipse(RSuperellipse shape, {bool doAntiAlias = true}) =>
      raw.clipRSuperellipse(shape, doAntiAlias: doAntiAlias);
  @override
  void clipPath(Path path, {bool doAntiAlias = true}) => raw.clipPath(path, doAntiAlias: doAntiAlias);
  @override
  Rect getLocalClipBounds() => raw.getLocalClipBounds();
  @override
  Rect getDestinationClipBounds() => raw.getDestinationClipBounds();
}

/// A canvas on which nothing appears.
class NoCanvas implements Canvas {
  int _saved = 1;

  @override
  void save() => _saved++;
  @override
  void saveLayer(Rect? bounds, Paint paint) => _saved++;
  @override
  void restore() => _saved = _saved > 1 ? _saved - 1 : 1;
  @override
  void restoreToCount(int count) => _saved = count;
  @override
  int getSaveCount() => _saved;
  @override
  Float64List getTransform() => Float64List.fromList(const [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]);
  @override
  Rect getLocalClipBounds() => Rect.largest;
  @override
  Rect getDestinationClipBounds() => Rect.largest;

  // Everything else draws, cuts or moves, and answers nothing.
  @override
  void noSuchMethod(Invocation invocation) {}
}
