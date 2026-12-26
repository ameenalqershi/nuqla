import 'package:flutter/material.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../shared/arabic_count.dart';

/// One day of the original chart: its letter, and above it the measured bar in the
/// place of the sample bar.
class ReportChartDay extends StatelessWidget {
  const ReportChartDay({super.key, required this.index, required this.days, required this.label, this.describe});
  final String Function(int)? describe;
  final int index;
  final List<(DateTime, int)> days;
  final Text label;
  static const _letters = {6: 'س', 7: 'ح', 1: 'ن', 2: 'ث', 3: 'ر', 4: 'خ', 5: 'ج'};
  static const _height = 105.0;

  @override
  Widget build(BuildContext context) {
    final glass = Glass.of(context);
    final week = days.length > 7 ? days.sublist(days.length - 7) : days;
    final day = index < week.length ? week[index] : null;
    final most = week.fold(0, (m, d) => d.$2 > m ? d.$2 : m);
    return Semantics(
      label: day == null
          ? null
          : '${day.$1.day}/${day.$1.month}: ${describe?.call(day.$2) ?? countedText(day.$2, 'رحلة')}',
      child: Stack(
        clipBehavior: Clip.none,
        children: [
          Positioned(
            left: 0,
            right: 0,
            top: -12 - _height,
            height: _height + 1,
            // The sample bars of the design are left out where measured ones stand.
            child: MeasuredBar(
              child: Align(
                alignment: Alignment.bottomCenter,
                child: Container(
                  key: ValueKey('report-bar-$index'),
                  height: day == null || most == 0 ? 0 : _height * day.$2 / most,
                  padding: const EdgeInsets.symmetric(horizontal: 4),
                  child: DecoratedBox(
                    decoration: BoxDecoration(
                      gradient: glass.bar(best: day != null && day.$2 == most),
                      borderRadius: const BorderRadius.vertical(top: Radius.circular(8), bottom: Radius.circular(3)),
                    ),
                    child: const SizedBox.expand(),
                  ),
                ),
              ),
            ),
          ),
          Positioned.fill(
            child: Text(
              day == null ? '' : _letters[day.$1.weekday]!,
              style: label.style,
              textAlign: label.textAlign,
              textDirection: label.textDirection,
              textHeightBehavior: label.textHeightBehavior,
            ),
          ),
        ],
      ),
    );
  }
}
