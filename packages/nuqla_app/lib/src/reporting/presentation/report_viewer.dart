import 'dart:typed_data';
import 'package:flutter/material.dart';
import '../../shared/money_text.dart';
import '../report_table.dart';

/// Shows the pages of a PDF file. The app that has a way to draw them gives it.
typedef PdfPages = Widget Function(Uint8List bytes);

/// A finished report opened inside the app: the rows of a CSV file as a list,
/// or the pages of a PDF file, and one button that hands the file to the phone.
class ReportViewer extends StatelessWidget {
  const ReportViewer({
    super.key,
    required this.title,
    required this.scope,
    required this.bytes,
    required this.share,
    this.pages,
  });

  final String title;

  /// The period and the city that the file covers.
  final String scope;
  final Uint8List bytes;
  final Future<void> Function() share;

  /// Null for a CSV file.
  final PdfPages? pages;

  static const _ink = Color(0xFF071A38), _muted = Color(0xFF5B6B80), _teal = Color(0xFF006E75);

  @override
  Widget build(BuildContext context) => Directionality(
    textDirection: TextDirection.rtl,
    child: Scaffold(
      key: const ValueKey('report-viewer'),
      backgroundColor: const Color(0xFFF4F8FA),
      appBar: AppBar(
        backgroundColor: _teal,
        foregroundColor: Colors.white,
        leading: IconButton(icon: const Icon(Icons.close), tooltip: 'إغلاق', onPressed: () => Navigator.pop(context)),
        title: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(title, style: const TextStyle(fontWeight: FontWeight.w700)),
            Text(scope, style: const TextStyle(fontSize: 13, color: Colors.white)),
          ],
        ),
      ),
      body: pages?.call(bytes) ?? _table(),
      bottomNavigationBar: SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(20, 8, 20, 12),
          child: FilledButton.icon(
            style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(52)),
            onPressed: share,
            icon: const Icon(Icons.ios_share),
            label: const Text('حفظ الملف أو مشاركته'),
          ),
        ),
      ),
    ),
  );

  Widget _table() {
    final table = ReportTable.read(bytes);
    if (table == null) return const Center(child: Text('تعذر عرض محتوى الملف'));
    if (table.rows.isEmpty) return const Center(child: Text('لا توجد بيانات في هذه الفترة'));
    return ListView.builder(
      padding: const EdgeInsets.all(16),
      itemCount: table.rows.length + 1,
      itemBuilder: (_, i) => i == 0 ? _summary(table) : _row(table, table.rows[i - 1]),
    );
  }

  Widget _summary(ReportTable table) => _card(const Color(0xFFE5F3F3), [
    _line('عدد السجلات', '${table.rows.length}'),
    for (final (i, name) in table.columns.indexed)
      if (table.total(i) case final sum?) _line('إجمالي ${_plain(name)}', '${_number(sum.toStringAsFixed(2))} ر.ي'),
  ]);

  Widget _row(ReportTable table, List<String> row) => _card(Colors.white, [
    Padding(
      padding: const EdgeInsets.only(bottom: 8),
      child: Text(
        row.first,
        style: const TextStyle(color: _ink, fontWeight: FontWeight.w700, fontSize: 15),
      ),
    ),
    for (final (i, name) in table.columns.indexed)
      if (row[i + 1].isNotEmpty) _line(_plain(name), '${_number(row[i + 1])} ${_unit(name)}'.trim()),
  ]);

  static Widget _card(Color color, List<Widget> children) => Container(
    margin: const EdgeInsets.only(bottom: 10),
    padding: const EdgeInsets.fromLTRB(16, 12, 16, 6),
    decoration: BoxDecoration(
      color: color,
      borderRadius: BorderRadius.circular(14),
      border: Border.all(color: const Color(0xFFDCE5EA)),
    ),
    child: Column(crossAxisAlignment: CrossAxisAlignment.stretch, children: children),
  );

  static Widget _line(String name, String value) => Padding(
    padding: const EdgeInsets.only(bottom: 6),
    child: Row(
      children: [
        Expanded(
          child: Text(name, style: const TextStyle(color: _muted)),
        ),
        Text(
          value,
          style: const TextStyle(color: _ink, fontWeight: FontWeight.w600),
        ),
      ],
    ),
  );

  static final _named = RegExp(r'^(.*) \((.*)\)$');
  static String _plain(String column) => _named.firstMatch(column)?.group(1) ?? column;

  /// A plain count needs no unit after it.
  static String _unit(String column) => switch (_named.firstMatch(column)?.group(2)) {
    null || 'عدد' => '',
    final unit => unit,
  };

  static String _number(String value) {
    final parts = value.split('.'), whole = int.tryParse(parts.first);
    if (whole == null) return value;
    final fraction = parts.length > 1 && int.tryParse(parts[1]) != 0 ? '.${parts[1]}' : '';
    return '${groupedDigits(whole)}$fraction';
  }
}
