import 'dart:convert';
import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_app/src/reporting/report_table.dart';

Uint8List csv(String text) => Uint8List.fromList(utf8.encode(text));

void main() {
  test('a report is read back with its quotes, commas and lines, without record identifiers', () {
    final table = ReportTable.read(csv('\uFEFFid,"البيان","الأجرة (ر.ي)","رحلات"\r\n1,"حدة، ""صنعاء""","1200.50","2"\r\n2,"سطر\nثانٍ","99.50","1"\r\n'))!;
    expect(table.columns, ['الأجرة (ر.ي)', 'رحلات']);
    expect(table.rows, [
      ['حدة، "صنعاء"', '1200.50', '2'],
      ['سطر\nثانٍ', '99.50', '1'],
    ]);
    expect(table.total(0), 1300);
    expect(table.total(1), isNull, reason: 'only money is summed');
  });

  test('a report without records has no totals, and what is no report is refused', () {
    final table = ReportTable.read(csv('id,"البيان","الأجرة (ر.ي)"\r\n'))!;
    expect(table.rows, isEmpty);
    expect(table.total(0), isNull);
    expect(ReportTable.read(csv('')), isNull);
    expect(ReportTable.read(Uint8List.fromList([0xFF, 0xFE, 0x00])), isNull);
  });
}
