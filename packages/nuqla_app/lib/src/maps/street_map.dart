import 'dart:async';
import 'dart:math' as math;
import 'package:flutter/gestures.dart';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import 'street_data.dart';
import 'street_painter.dart';

/// A map drawn by the app itself from open street data, for when there is no map key.
///
/// It shows [scene] whole at first. Moving it by hand is kept for a while, then the scene comes back.
final class StreetMap extends StatefulWidget {
  const StreetMap({
    super.key,
    required this.scene,
    this.padding = EdgeInsets.zero,
    this.moving,
    this.selected,
    this.note,
  });

  final MapScene scene;

  /// What other parts of the screen cover.
  final EdgeInsets padding;

  /// Set to choose the point under a pin that stays in the middle.
  final VoidCallback? moving;
  final ValueChanged<GeoPoint>? selected;

  /// Said at the foot of the map when something on it is missing.
  final String? note;

  @override
  State<StreetMap> createState() => _StreetMapState();
}

/// Takes the touch at once: the screen under the map listens for swipes too.
final class _MapGestures extends ScaleGestureRecognizer {
  @override
  void addAllowedPointer(PointerDownEvent event) {
    super.addAllowedPointer(event);
    resolve(GestureDisposition.accepted);
  }
}

final class _StreetMapState extends State<StreetMap> with TickerProviderStateMixin {
  static const _nearest = 2.4, _farthest = .02, _street = .7;

  /// A trip across a wide city still fits a small picture, further than a hand may zoom out.
  static const _whole = .008;
  static const _returns = Duration(seconds: 12), _settles = Duration(milliseconds: 350);

  late final _glide = AnimationController(vsync: this, duration: const Duration(milliseconds: 900));
  late final _pulse = AnimationController(vsync: this, duration: const Duration(seconds: 2));
  StreetData? _data;
  Size _size = Size.zero;
  MapView? _from, _to;
  Offset? _carFrom;
  double _heading = 0;
  Timer? _idle;
  bool _byHand = false, _moved = false;
  double _startScale = 1;
  Offset _startFocus = Offset.zero;

  bool get _picks => widget.selected != null;

  @override
  void initState() {
    super.initState();
    unawaited(_load());
    _glide.addListener(() => setState(() {}));
    _beat();
  }

  void _beat() {
    if (widget.scene.pulses) {
      if (!_pulse.isAnimating) unawaited(_pulse.repeat());
    } else {
      _pulse.stop();
    }
  }

  Future<void> _load() async {
    final near = widget.scene.points.firstOrNull;
    if (near == null) return;
    StreetData data;
    try {
      data = await (StreetData.around(near) ?? Future.value(StreetData.empty(near)));
    } catch (_) {
      data = StreetData.empty(near);
    }
    if (mounted) setState(() => _data = data);
  }

  @override
  void didUpdateWidget(StreetMap old) {
    super.didUpdateWidget(old);
    _beat();
    final data = _data;
    if (data == null) return unawaited(_load());
    final points = widget.scene.points;
    if (points.isNotEmpty && !data.bounds.contains(data.at(points.first))) {
      _data = null;
      _from = _to = null;
      unawaited(_load());
      return;
    }
    final was = old.scene.car, now = widget.scene.car;
    if (was != null && now != null && !MapScene.at(was, now)) {
      final moved = data.at(now) - data.at(was);
      _carFrom = _car(data, was);
      if (moved.distance > 3) _heading = moved.direction;
    }
    if (_picks || old.scene.same(widget.scene) && old.padding == widget.padding) return;
    _follow();
  }

  /// Where the car is drawn: between its last two positions while it glides.
  Offset? _car(StreetData data, [GeoPoint? at]) {
    final car = at ?? widget.scene.car, from = _carFrom;
    if (car == null) return null;
    return from == null || !_glide.isAnimating ? data.at(car) : Offset.lerp(from, data.at(car), _glide.value);
  }

  void _follow() {
    if (_size.isEmpty || _data == null) return;
    if (!_byHand) {
      _from = _view;
      _to = _fit();
    }
    unawaited(_glide.forward(from: 0));
  }

  MapView get _view {
    final to = _to ??= _fit(), from = _from;
    return from == null || !_glide.isAnimating ? to : MapView.lerp(from, to, Curves.easeInOut.transform(_glide.value));
  }

  /// All the points of the scene inside the free part of the rectangle.
  MapView _fit() {
    final data = _data!, open = widget.padding.deflateRect(Offset.zero & _size);
    // A pin stands above its point and its name below.
    final free = Rect.fromLTRB(open.left + 28, open.top + 48, open.right - 28, open.bottom - 28);
    final points = [for (final p in widget.scene.points) data.at(p)];
    var box = Rect.fromPoints(points.first, points.first);
    for (final p in points) {
      box = box.expandToInclude(Rect.fromPoints(p, p));
    }
    final scale = math
        .min(math.max(free.width, 40) / math.max(box.width, 1), math.max(free.height, 40) / math.max(box.height, 1))
        .clamp(_whole, widget.scene.closest ?? _street);
    return MapView(box.center - (free.center - _size.center(Offset.zero)) / scale, scale);
  }

  void _hold() {
    _idle?.cancel();
    if (!_byHand && _picks) widget.moving?.call();
    _to = _view;
    _from = null;
    _byHand = true;
  }

  void _release() {
    _idle?.cancel();
    _idle = Timer(_picks ? _settles : _returns, () {
      if (!mounted || _data == null) return;
      _byHand = false;
      if (_picks) {
        widget.selected!(_data!.point(_view.toMap(_pin, _size)));
      } else {
        _follow();
      }
    });
  }

  Offset get _pin => widget.padding.deflateRect(Offset.zero & _size).center;

  void _zoom(double by, Offset around) {
    final view = _view, scale = (view.scale * by).clamp(_farthest, _nearest), fixed = view.toMap(around, _size);
    setState(() => _to = MapView(fixed - (around - _size.center(Offset.zero)) / scale, scale));
  }

  @override
  void dispose() {
    _idle?.cancel();
    _glide.dispose();
    _pulse.dispose();
    super.dispose();
  }

  Widget _gestures({
    required GestureScaleStartCallback start,
    required GestureScaleUpdateCallback update,
    required VoidCallback end,
    required Widget child,
  }) => Semantics(
    container: true,
    label: 'خريطة',
    child: RawGestureDetector(
      behavior: HitTestBehavior.opaque,
      excludeFromSemantics: true,
      gestures: {
        _MapGestures: GestureRecognizerFactoryWithHandlers<_MapGestures>(
          _MapGestures.new,
          (r) => r
            ..onStart = start
            ..onUpdate = update
            ..onEnd = (_) => end(),
        ),
      },
      child: child,
    ),
  );

  Widget? _note() => widget.note == null
      ? null
      : Align(
          alignment: Alignment.bottomCenter,
          child: Padding(
            padding: EdgeInsets.only(bottom: widget.padding.bottom + 18),
            child: DecoratedBox(
              decoration: GlassBox(Glass.of(context), kind: GlassKind.pane, radius: 13),
              child: Padding(
                padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 5),
                child: Text(
                  widget.note!,
                  textDirection: TextDirection.rtl,
                  style: Glass.of(context).words(12.3, color: Glass.of(context).quiet),
                ),
              ),
            ),
          ),
        );

  @override
  Widget build(BuildContext context) => LayoutBuilder(
    builder: (context, box) {
      final data = _data;
      if (_size != box.biggest) {
        _size = box.biggest;
        if (!_byHand) _from = _to = null;
      }
      if (data == null || _size.isEmpty || widget.scene.points.isEmpty) {
        return ColoredBox(color: Glass.of(context).map.land, child: const SizedBox.expand());
      }
      return Listener(
        onPointerSignal: (event) {
          if (event is! PointerScrollEvent) return;
          _hold();
          _zoom(math.exp(-event.scrollDelta.dy / 400), _picks ? _pin : event.localPosition);
          _release();
        },
        child: _gestures(
          start: (d) {
            _startScale = _view.scale;
            _startFocus = _view.toMap(d.localFocalPoint, _size);
          },
          update: (d) {
            // A touch without a move changes nothing.
            if (!_moved && d.focalPointDelta == Offset.zero && d.scale == 1) return;
            if (!_moved) _hold();
            _moved = true;
            final scale = (_startScale * d.scale).clamp(_farthest, _nearest);
            setState(() => _to = MapView(_startFocus - (d.localFocalPoint - _size.center(Offset.zero)) / scale, scale));
          },
          end: () {
            if (_moved) _release();
            _moved = false;
          },
          child: ClipRect(
            child: CustomPaint(
              size: Size.infinite,
              painter: StreetPainter(
                glass: Glass.of(context),
                data: data,
                scene: widget.scene,
                view: _view,
                car: _car(data),
                heading: _heading,
                pin: _picks ? _pin : null,
                padding: widget.padding,
                pulse: _pulse,
              ),
              child: _note(),
            ),
          ),
        ),
      );
    },
  );
}
