import 'dart:async';
import 'dart:math' as math;
import 'package:flutter/material.dart';

/// Shared motion tokens; MediaQuery accessibility settings always win.
abstract final class MotionSpecs {
  static const quick = Duration(milliseconds: 120);
  static const standard = Duration(milliseconds: 220);
  static const settle = Duration(milliseconds: 360);
  static const holdConfirm = Duration(milliseconds: 1050);
  static const spring = Curves.easeOutBack;
  /// Set true on low-memory/low-refresh devices to skip decorative motion.
  static bool forceReducedMotion = false;
  static Duration duration(BuildContext c, Duration d) =>
      forceReducedMotion || MediaQuery.disableAnimationsOf(c) ? Duration.zero : d;
}

class ToggleSquashSwitch extends StatelessWidget {
  const ToggleSquashSwitch({super.key, required this.value, required this.onChanged, this.enabled = true});
  final bool value;
  final ValueChanged<bool> onChanged;
  final bool enabled;
  @override
  Widget build(BuildContext c) => GestureDetector(
    onTap: enabled ? () => onChanged(!value) : null,
    child: AnimatedContainer(duration: MotionSpecs.duration(c, MotionSpecs.standard),
      width: 48, height: 28, padding: const EdgeInsets.all(3),
      decoration: BoxDecoration(color: value ? Colors.teal : Colors.blueGrey.shade200, borderRadius: BorderRadius.circular(20)),
      child: AnimatedAlign(duration: MotionSpecs.duration(c, MotionSpecs.standard), curve: MotionSpecs.spring,
        alignment: value ? Alignment.centerRight : Alignment.centerLeft,
        child: AnimatedContainer(duration: MotionSpecs.duration(c, MotionSpecs.standard),
          width: value ? 24 : 22, height: 22,
          decoration: BoxDecoration(color: Colors.white, borderRadius: BorderRadius.circular(20))))));
}

class HoldToConfirmButton extends StatefulWidget {
  const HoldToConfirmButton({super.key, required this.label, required this.onConfirmed, this.color = Colors.red, this.compact = false, this.duration = MotionSpecs.holdConfirm});
  final String label;
  final FutureOr<void> Function() onConfirmed;
  final Color color;
  final bool compact;
  final Duration duration;
  @override
  State<HoldToConfirmButton> createState() => _HoldToConfirmButtonState();
}
class _HoldToConfirmButtonState extends State<HoldToConfirmButton> with SingleTickerProviderStateMixin {
  late final AnimationController _hold = AnimationController(vsync: this, duration: MotionSpecs.holdConfirm);
  bool _fired = false;
  Timer? _holdTimer;
  @override
  void dispose() { _holdTimer?.cancel(); _hold.dispose(); super.dispose(); }
  void _start() {
    _fired = false;
    _holdTimer?.cancel();
    _hold.forward(from: 0);
    _holdTimer = Timer(widget.duration, () {
      if (!mounted || _fired) return;
      _fired = true;
      widget.onConfirmed();
    });
  }
  void _cancel() {
    if (_fired) return;
    _holdTimer?.cancel();
    _hold.reverse();
  }
  @override
  Widget build(BuildContext context) {
    return Listener(
      behavior: HitTestBehavior.opaque,
      onPointerDown: (_) => _start(),
      onPointerUp: (_) => _cancel(),
      onPointerCancel: (_) => _cancel(),
      child: AnimatedBuilder(
        animation: _hold,
        builder: (context, _) {
          final reduced = MotionSpecs.forceReducedMotion || MediaQuery.disableAnimationsOf(context);
          final progress = reduced ? 0.0 : _hold.value;
          final face = widget.compact
              ? SizedBox(
                  width: 42,
                  height: 42,
                  child: Center(child: Icon(Icons.delete_outline, color: widget.color)),
                )
              : OutlinedButton.icon(
                  onPressed: null,
                  icon: Icon(Icons.warning_amber, color: widget.color),
                  label: Text('Hold: ${widget.label}', style: TextStyle(color: widget.color)),
                );
          return Stack(
            alignment: Alignment.centerLeft,
            children: [
              face,
              Positioned.fill(
                child: ClipRRect(
                  borderRadius: BorderRadius.circular(8),
                  child: Align(
                    alignment: Alignment.centerLeft,
                    child: FractionallySizedBox(
                      widthFactor: progress,
                      child: ColoredBox(color: widget.color.withValues(alpha: .22)),
                    ),
                  ),
                ),
              ),
            ],
          );
        },
      ),
    );
  }
}

class MagneticButton extends StatefulWidget {
  const MagneticButton({super.key, required this.onPressed, required this.child, this.style});
  final VoidCallback? onPressed;
  final Widget child;
  final ButtonStyle? style;
  @override
  State<MagneticButton> createState() => _MagneticButtonState();
}
class _MagneticButtonState extends State<MagneticButton> {
  Offset _offset = Offset.zero;
  @override
  Widget build(BuildContext c) => MouseRegion(
    onHover: (e) {
      if (MotionSpecs.forceReducedMotion || MediaQuery.disableAnimationsOf(c)) return;
      final b = context.findRenderObject() as RenderBox?;
      if (b == null || !b.hasSize) return;
      final p = b.globalToLocal(e.position) - b.size.center(Offset.zero);
      setState(() => _offset = Offset((p.dx / b.size.width * 5).clamp(-4, 4).toDouble(), (p.dy / b.size.height * 5).clamp(-4, 4).toDouble()));
    },
    onExit: (_) => setState(() => _offset = Offset.zero),
    child: AnimatedContainer(duration: MotionSpecs.duration(c, MotionSpecs.quick), curve: Curves.easeOutCubic,
      transform: Matrix4.translationValues(_offset.dx, _offset.dy, 0),
      child: FilledButton(onPressed: widget.onPressed, style: widget.style, child: Transform.translate(
        offset: _offset * .35, child: widget.child))));
}

class TabPillGlide extends StatefulWidget {
  const TabPillGlide({super.key, required this.labels, required this.selectedIndex, required this.onSelected}) : assert(labels.length > 0);
  final List<String> labels;
  final int selectedIndex;
  final ValueChanged<int> onSelected;
  @override
  State<TabPillGlide> createState() => _TabPillGlideState();
}

class _TabPillGlideState extends State<TabPillGlide> with SingleTickerProviderStateMixin {
  late final AnimationController _controller = AnimationController(vsync: this, duration: MotionSpecs.settle);
  Animation<double> _leading = const AlwaysStoppedAnimation<double>(0);
  Animation<double> _trailing = const AlwaysStoppedAnimation<double>(0);
  double _availableWidth = 0;
  bool _initialized = false;

  void _setTarget(double width, {required bool animate}) {
    final itemWidth = width / widget.labels.length;
    final targetLeading = widget.selectedIndex * itemWidth;
    final targetTrailing = (widget.selectedIndex + 1) * itemWidth;
    if (!_initialized || !animate) {
      _controller.stop();
      _leading = AlwaysStoppedAnimation(targetLeading);
      _trailing = AlwaysStoppedAnimation(targetTrailing);
      _initialized = true;
      return;
    }
    final fromLeading = _leading.value;
    final fromTrailing = _trailing.value;
    _controller.duration = MotionSpecs.duration(context, MotionSpecs.settle);
    _leading = Tween<double>(begin: fromLeading, end: targetLeading).animate(
      CurvedAnimation(parent: _controller, curve: Curves.easeOutCubic));
    _trailing = Tween<double>(begin: fromTrailing, end: targetTrailing).animate(
      CurvedAnimation(parent: _controller, curve: Curves.easeOutBack));
    _controller.forward(from: 0);
  }

  @override
  void didUpdateWidget(covariant TabPillGlide oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.selectedIndex != widget.selectedIndex && _availableWidth > 0) {
      _setTarget(_availableWidth, animate: true);
    }
  }

  @override
  void dispose() { _controller.dispose(); super.dispose(); }

  @override
  Widget build(BuildContext context) => LayoutBuilder(builder: (context, constraints) {
    if (_availableWidth != constraints.maxWidth) {
      _availableWidth = constraints.maxWidth;
      _setTarget(_availableWidth, animate: false);
    }
    return SizedBox(height: 42, child: AnimatedBuilder(animation: _controller, builder: (context, _) {
      final left = _leading.value;
      final width = math.max(0, _trailing.value - left).toDouble();
      return Stack(children: [
        Positioned(left: left, top: 2, bottom: 2, width: width,
          child: DecoratedBox(decoration: BoxDecoration(
            color: Theme.of(context).colorScheme.primaryContainer,
            borderRadius: BorderRadius.circular(24)))),
        Row(children: List.generate(widget.labels.length, (i) => Expanded(child: TextButton(
          onPressed: () => widget.onSelected(i),
          child: Text(widget.labels[i], style: TextStyle(fontWeight: i == widget.selectedIndex ? FontWeight.bold : FontWeight.normal)))))),
      ]);
    }));
  });
}

class SkeletonHandoff extends StatefulWidget {
  const SkeletonHandoff({super.key, required this.loading, required this.child, this.placeholder});
  final bool loading;
  final Widget child;
  final Widget? placeholder;
  @override
  State<SkeletonHandoff> createState() => _SkeletonHandoffState();
}
class _SkeletonHandoffState extends State<SkeletonHandoff> with SingleTickerProviderStateMixin {
  late final AnimationController _shine = AnimationController(
    vsync: this, duration: const Duration(milliseconds: 1250),
  );

  @override
  void dispose() { _shine.dispose(); super.dispose(); }

  @override
  Widget build(BuildContext context) {
    final reduced = MotionSpecs.forceReducedMotion || MediaQuery.disableAnimationsOf(context);
    if (!widget.loading || reduced) {
      _shine.stop();
      _shine.value = 0;
    } else if (!_shine.isAnimating) {
      _shine.repeat();
    }

    final skeleton = widget.placeholder ?? Column(
      children: List.generate(4, (_) => Container(
        height: 46,
        margin: const EdgeInsets.symmetric(vertical: 4),
        decoration: BoxDecoration(
          color: Colors.white,
          borderRadius: BorderRadius.circular(6),
        ),
      )),
    );

    final loadingView = AnimatedBuilder(
      key: const ValueKey('skeleton'),
      animation: _shine,
      builder: (context, _) {
        return ShaderMask(
          blendMode: BlendMode.srcATop,
          shaderCallback: (rect) => LinearGradient(
            begin: Alignment(-1 + 2 * _shine.value, 0),
            end: Alignment(-.3 + 2 * _shine.value, 0),
            colors: [Colors.grey.shade300, Colors.grey.shade100, Colors.grey.shade300],
          ).createShader(rect),
          child: skeleton,
        );
      },
    );

    final loadedView = TweenAnimationBuilder<double>(
      key: const ValueKey('loaded'),
      tween: Tween<double>(begin: 0, end: 1),
      duration: MotionSpecs.duration(context, MotionSpecs.standard),
      curve: Curves.easeOutCubic,
      builder: (context, value, child) => Transform.translate(
        offset: Offset(0, (1 - value) * 5),
        child: Transform.scale(scale: .985 + (.015 * value), child: child),
      ),
      child: widget.child,
    );

    return AnimatedSwitcher(
      duration: MotionSpecs.duration(context, MotionSpecs.standard),
      switchInCurve: Curves.easeOutCubic,
      transitionBuilder: (child, animation) {
        final curved = CurvedAnimation(parent: animation, curve: Curves.easeOutCubic, reverseCurve: Curves.easeInCubic);
        return ClipRect(
          child: SizeTransition(
            axis: Axis.vertical,
            axisAlignment: -1,
            sizeFactor: curved,
            child: SlideTransition(
              position: Tween<Offset>(begin: const Offset(0, .035), end: Offset.zero).animate(curved),
              child: child,
            ),
          ),
        );
      },
      child: widget.loading ? loadingView : loadedView,
    );
  }
}

class StaggeredReveal extends StatefulWidget {
  const StaggeredReveal({super.key, required this.index, required this.child});
  final int index;
  final Widget child;
  @override
  State<StaggeredReveal> createState() => _StaggeredRevealState();
}
class _StaggeredRevealState extends State<StaggeredReveal> {
  bool _visible = false;
  @override
  void initState() {
    super.initState();
    _scheduleReveal();
  }
  @override
  void didUpdateWidget(covariant StaggeredReveal oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.index != widget.index) {
      _visible = false;
      _scheduleReveal();
    }
  }
  void _scheduleReveal() {
    Future<void>.delayed(Duration(milliseconds: widget.index.clamp(0, 10).toInt() * 28), () {
      if (mounted) setState(() => _visible = true);
    });
  }
  @override
  Widget build(BuildContext context) {
    if (MotionSpecs.forceReducedMotion || MediaQuery.disableAnimationsOf(context)) return widget.child;
    return AnimatedScale(
      scale: _visible ? 1 : .97,
      duration: MotionSpecs.duration(context, MotionSpecs.standard),
      child: AnimatedSlide(
        offset: _visible ? Offset.zero : const Offset(0, .035),
        duration: MotionSpecs.duration(context, MotionSpecs.standard),
        child: widget.child,
      ),
    );
  }
}

enum MotionActionState { idle, running, success, error }
class ActionProgressButton extends StatefulWidget {
  const ActionProgressButton({super.key, required this.label, required this.action, this.onError});
  final String label;
  final Future<void> Function() action;
  final ValueChanged<Object>? onError;
  @override
  State<ActionProgressButton> createState() => _ActionProgressButtonState();
}
class _ActionProgressButtonState extends State<ActionProgressButton> {
  MotionActionState _state = MotionActionState.idle;
  Timer? _progressTimer;
  double _progress = 0;

  @override
  void dispose() { _progressTimer?.cancel(); super.dispose(); }

  Future<void> _run() async {
    if (_state == MotionActionState.running) return;
    _progressTimer?.cancel();
    setState(() { _state = MotionActionState.running; _progress = 0; });
    _progressTimer = Timer.periodic(const Duration(milliseconds: 90), (_) {
      if (!mounted) return;
      setState(() => _progress = math.min(.92, _progress + .035).toDouble());
    });
    try {
      await widget.action();
      _progressTimer?.cancel();
      if (!mounted) return;
      setState(() { _state = MotionActionState.success; _progress = 1; });
      await Future<void>.delayed(MotionSpecs.duration(context, const Duration(milliseconds: 450)));
      if (mounted) setState(() { _state = MotionActionState.idle; _progress = 0; });
    } catch (e) {
      _progressTimer?.cancel();
      if (!mounted) return;
      setState(() { _state = MotionActionState.error; _progress = 0; });
      widget.onError?.call(e);
    }
  }

  @override
  Widget build(BuildContext c) => AnimatedContainer(duration: MotionSpecs.duration(c, MotionSpecs.standard),
    width: _state == MotionActionState.running ? 190 : null,
    child: FilledButton(onPressed: _state == MotionActionState.running ? null : _run,
      child: AnimatedSwitcher(duration: MotionSpecs.duration(c, MotionSpecs.quick), transitionBuilder: (child, animation) => ScaleTransition(
        scale: animation, child: SizeTransition(axis: Axis.horizontal, sizeFactor: animation, child: child)), child: switch (_state) {
        MotionActionState.running => SizedBox(key: const ValueKey('progress'), height: 18, width: 120,
          child: LinearProgressIndicator(value: _progress, minHeight: 4)),
        MotionActionState.success => const Icon(Icons.check_circle, key: ValueKey('success')),
        MotionActionState.error => const Text('Retry', key: ValueKey('retry')),
        MotionActionState.idle => Text(widget.label, key: const ValueKey('idle')),
      })));
}

class OriginAwareMenuButton<T> extends StatelessWidget {
  const OriginAwareMenuButton({super.key, required this.items, required this.onSelected, this.icon = Icons.more_horiz});
  final List<PopupMenuEntry<T>> items;
  final ValueChanged<T> onSelected;
  final IconData icon;
  @override
  Widget build(BuildContext c) => Builder(builder: (buttonContext) => IconButton(icon: Icon(icon), onPressed: () {
    final b = buttonContext.findRenderObject() as RenderBox;
    final overlay = Overlay.of(buttonContext).context.findRenderObject() as RenderBox;
    final topLeft = b.localToGlobal(Offset.zero, ancestor: overlay);
    final rect = Rect.fromLTWH(topLeft.dx, topLeft.dy, b.size.width, b.size.height);
    showMenu<T>(context: buttonContext, position: RelativeRect.fromRect(rect, Offset.zero & overlay.size), items: items)
      .then((v) { if (v != null) onSelected(v); });
  }));
}

class SearchExpand extends StatefulWidget {
  const SearchExpand({super.key, this.onSubmitted, this.onChanged, this.hintText = 'Barcode / SKU / item'});
  final ValueChanged<String>? onSubmitted;
  final ValueChanged<String>? onChanged;
  final String hintText;
  @override
  State<SearchExpand> createState() => _SearchExpandState();
}
class _SearchExpandState extends State<SearchExpand> {
  final _controller = TextEditingController();
  final _focus = FocusNode();
  bool _expanded = false;
  @override
  void dispose() { _controller.dispose(); _focus.dispose(); super.dispose(); }
  @override
  Widget build(BuildContext c) => AnimatedContainer(duration: MotionSpecs.duration(c, MotionSpecs.standard),
    curve: Curves.easeOutCubic, width: _expanded ? 230 : 44,
    child: _expanded ? TextField(controller: _controller, focusNode: _focus, autofocus: true,
      decoration: InputDecoration(isDense: true, hintText: widget.hintText, suffixIcon: IconButton(icon: const Icon(Icons.close),
        onPressed: () { _controller.clear(); _focus.unfocus(); widget.onChanged?.call(''); setState(() => _expanded = false); })),
      onChanged: widget.onChanged, onSubmitted: widget.onSubmitted ?? (_) {})
    : IconButton(tooltip: 'Search item', icon: const Icon(Icons.search), onPressed: () => setState(() => _expanded = true)));
}

class VelocityTiltSlider extends StatefulWidget {
  const VelocityTiltSlider({super.key, required this.value, required this.min, required this.max, required this.onChanged});
  final double value, min, max;
  final ValueChanged<double> onChanged;
  @override
  State<VelocityTiltSlider> createState() => _VelocityTiltSliderState();
}
class _VelocityTiltSliderState extends State<VelocityTiltSlider> {
  double _tilt = 0, _lastValue = 0;
  DateTime? _lastTime;
  @override
  Widget build(BuildContext c) => Column(children: [
    Transform.rotate(angle: _tilt, child: DecoratedBox(
      decoration: BoxDecoration(color: Theme.of(c).colorScheme.primaryContainer, borderRadius: BorderRadius.circular(10)),
      child: Padding(padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4), child: Text(widget.value.toStringAsFixed(1))))),
    Slider(value: widget.value.clamp(widget.min, widget.max).toDouble(), min: widget.min, max: widget.max,
      onChanged: (v) {
        final now = DateTime.now();
        final dt = _lastTime == null ? .016 : math.max(.008, now.difference(_lastTime!).inMicroseconds / 1000000);
        final velocity = (v - _lastValue) / dt;
        setState(() => _tilt = (MotionSpecs.forceReducedMotion || MediaQuery.disableAnimationsOf(c)) ? 0 : (velocity * .018).clamp(-.22, .22).toDouble());
        _lastValue = v; _lastTime = now; widget.onChanged(v);
      }, onChangeEnd: (_) => setState(() => _tilt = 0)),
  ]);
}

class LiquidHeartButton extends StatefulWidget {
  const LiquidHeartButton({super.key, required this.selected, required this.onChanged, this.size = 26});
  final bool selected;
  final ValueChanged<bool> onChanged;
  final double size;
  @override
  State<LiquidHeartButton> createState() => _LiquidHeartButtonState();
}
class _LiquidHeartButtonState extends State<LiquidHeartButton> with SingleTickerProviderStateMixin {
  late final AnimationController _wave = AnimationController(vsync: this, duration: const Duration(milliseconds: 650));
  double _from = 0, _to = 0;
  @override
  void initState() { super.initState(); _from = _to = widget.selected ? 1 : 0; }
  @override
  void dispose() { _wave.dispose(); super.dispose(); }
  @override
  Widget build(BuildContext c) => IconButton(tooltip: widget.selected ? 'Unfavorite' : 'Favorite',
    onPressed: () { _from = widget.selected ? 1 : 0; _to = widget.selected ? 0 : 1; widget.onChanged(!widget.selected); if (!MotionSpecs.forceReducedMotion && !MediaQuery.disableAnimationsOf(c)) _wave.forward(from: 0); else setState(() => _from = _to); },
    icon: AnimatedBuilder(animation: _wave, builder: (_, __) {
      final slosh = math.sin(_wave.value * math.pi * 4) * (1 - _wave.value) * 4;
      final fill = _from + (_to - _from) * Curves.easeOutCubic.transform(_wave.value);
      return SizedBox(width: widget.size, height: widget.size, child: Stack(alignment: Alignment.center, children: [
        Icon(Icons.favorite_border, size: widget.size, color: Colors.blueGrey),
        ClipRect(child: Align(alignment: Alignment.bottomCenter, heightFactor: fill,
          child: Transform.translate(offset: Offset(0, slosh), child: Icon(Icons.favorite, size: widget.size, color: Colors.red)))),
      ]));
    }));
}
