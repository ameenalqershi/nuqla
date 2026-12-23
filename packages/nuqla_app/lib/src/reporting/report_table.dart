import 'dart:convert';
import 'dart:typed_data';

/// A finished CSV report read back for the screen: exactly the rows of the
/// file, without the record identifiers that only a spreadsheet needs.
final class ReportTable {
  ReportTable._(this.columns, this.rows);

  /// The names after the description of a row, each with its unit.
  final List<String> columns;
  final List<List<String>> rows;

  static ReportTable? read(Uint8List bytes) {
    final List<List<String>> lines;
    try {
      lines = _lines(utf8.decode(bytes).replaceFirst('\uFEFF', ''));
    } on FormatException {
      return null;
    }
    if (lines.isEmpty || lines.first.length < 2) return null;
    final width = lines.first.length;
    return ReportTable._(lines.first.sublist(2), [
      for (final line in lines.skip(1))
        if (line.length == width) line.sublist(1),
    ]);
  }

  /// The sum of a money column; null for the others, which have no meaningful sum.
  double? total(int column) {
    if (!columns[column].contains('ر.ي') || rows.isEmpty) return null;
    return rows.fold<double>(0, (sum, row) => sum + (double.tryParse(row[column + 1]) ?? 0));
  }

  static List<List<String>> _lines(String text) {
    final lines = <List<String>>[];
    var line = <String>[], cell = StringBuffer(), quoted = false;
    for (var i = 0; i < text.length; i++) {
      final c = text[i];
      if (quoted) {
        if (c != '"') {
          cell.write(c);
        } else if (i + 1 < text.length && text[i + 1] == '"') {
          cell.write(c);
          i++;
        } else {
          quoted = false;
        }
      } else if (c == '"') {
        quoted = true;
      } else if (c == ',') {
        line.add('$cell');
        cell = StringBuffer();
      } else if (c == '\n') {
        lines.add([...line, '$cell']);
        line = [];
        cell = StringBuffer();
      } else if (c != '\r') {
        cell.write(c);
      }
    }
    if (line.isNotEmpty || cell.isNotEmpty) lines.add([...line, '$cell']);
    return lines;
  }
}
