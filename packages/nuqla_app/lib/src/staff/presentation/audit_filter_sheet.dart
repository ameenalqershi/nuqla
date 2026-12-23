import 'package:flutter/material.dart';
import '../../shared/app_clock.dart';
import '../../shared/yemen_time.dart';
import '../audit_log_controller.dart';

/// The text of the audit list and its sheet, in the original fonts.
TextStyle auditStyle(double size, FontWeight weight, Color color) => TextStyle(
  fontFamily: 'Tajawal',
  fontFamilyFallback: const ['NuqlaSymbols'],
  fontSize: size,
  fontWeight: weight,
  color: color,
  height: 1.22,
);

const _ink = Color(0xFF0B1B3B), _muted = Color(0xFF607586), _teal = Color(0xFF00B59E), _dark = Color(0xFF006F79);

/// The period in words, with its days when they were chosen.
String auditPeriodText(AuditQuery q) => q.period != AuditPeriod.range || q.from == null || q.to == null
    ? q.period.label
    : q.from == q.to
    ? dateText(q.from!)
    : '${dateText(q.from!)} – ${dateText(q.to!)}';

/// Asks for the kinds of action and the period. Null when the sheet was closed without a choice.
Future<AuditQuery?> chooseAuditFilter(BuildContext context, AuditQuery current) => showModalBottomSheet<AuditQuery>(
  context: context,
  isScrollControlled: true,
  showDragHandle: true,
  backgroundColor: Colors.white,
  builder: (_) => _AuditFilterSheet(current),
);

class _AuditFilterSheet extends StatefulWidget {
  const _AuditFilterSheet(this.current);
  final AuditQuery current;
  @override
  State<_AuditFilterSheet> createState() => _AuditFilterSheetState();
}

class _AuditFilterSheetState extends State<_AuditFilterSheet> {
  late var _q = widget.current;

  Future<void> _range() async {
    final today = yemenTime(appClock.now());
    final day = DateTime(today.year, today.month, today.day);
    final picked = await showDateRangePicker(
      context: context,
      firstDate: DateTime(2024),
      lastDate: day,
      initialDateRange: _q.from != null && _q.to != null ? DateTimeRange(start: _q.from!, end: _q.to!) : null,
      helpText: 'اختر الفترة',
      saveText: 'تم',
    );
    if (picked == null || !mounted) return;
    setState(() => _q = _q.copyWith(period: AuditPeriod.range, from: picked.start, to: picked.end));
  }

  Widget _chip(String label, bool on, VoidCallback tap, String key) => FilterChip(
    key: ValueKey(key),
    label: Text(label, style: auditStyle(13, FontWeight.w700, on ? Colors.white : _ink)),
    selected: on,
    showCheckmark: false,
    selectedColor: _teal,
    backgroundColor: const Color(0xFFF4F8FA),
    side: BorderSide(color: on ? _teal : const Color(0xFFE0E9ED)),
    shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(12)),
    onSelected: (_) => tap(),
  );

  Widget _heading(String text) => Padding(
    padding: const EdgeInsets.only(top: 14, bottom: 8),
    child: Text(text, style: auditStyle(15, FontWeight.w700, _ink)),
  );

  @override
  Widget build(BuildContext context) => Directionality(
    textDirection: TextDirection.rtl,
    child: SafeArea(
      child: SingleChildScrollView(
        padding: const EdgeInsets.fromLTRB(20, 0, 20, 16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text('تصفية السجل', style: auditStyle(20, FontWeight.w700, _ink)),
            _heading('نوع العملية'),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                for (final (i, (name, _)) in auditKinds.indexed)
                  _chip(name, _q.kinds.contains(i), () {
                    final kinds = {..._q.kinds};
                    if (!kinds.remove(i)) kinds.add(i);
                    setState(() => _q = _q.copyWith(kinds: kinds));
                  }, 'audit-kind-$i'),
              ],
            ),
            _heading('الفترة'),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                for (final p in AuditPeriod.values)
                  _chip(
                    p == AuditPeriod.range && _q.period == p ? auditPeriodText(_q) : p.label,
                    _q.period == p,
                    p == AuditPeriod.range
                        ? _range
                        : () => setState(() => _q = AuditQuery(text: _q.text, kinds: _q.kinds, period: p)),
                    'audit-period-${p.name}',
                  ),
              ],
            ),
            const SizedBox(height: 22),
            Row(
              children: [
                Expanded(
                  child: FilledButton(
                    key: const ValueKey('audit-filter-apply'),
                    style: FilledButton.styleFrom(
                      backgroundColor: _teal,
                      minimumSize: const Size(0, 52),
                      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(14)),
                    ),
                    onPressed: () => Navigator.pop(context, _q),
                    child: Text('عرض النتائج', style: auditStyle(16, FontWeight.w700, Colors.white)),
                  ),
                ),
                const SizedBox(width: 10),
                TextButton(
                  key: const ValueKey('audit-filter-reset'),
                  onPressed: _q.narrowed ? () => setState(() => _q = _q.cleared) : null,
                  style: TextButton.styleFrom(minimumSize: const Size(0, 52)),
                  child: Text('مسح الكل', style: auditStyle(15, FontWeight.w700, _q.narrowed ? _dark : _muted)),
                ),
              ],
            ),
          ],
        ),
      ),
    ),
  );
}
