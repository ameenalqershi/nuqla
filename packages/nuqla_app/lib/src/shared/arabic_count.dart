/// One counted thing in the forms Arabic uses: one, two, three to ten, and eleven to ninety-nine.
typedef CountedNoun = (String one, String two, String few, String many);

const arabicUnits = <String, CountedNoun>{
  'يوم': ('يوم واحد', 'يومان', 'أيام', 'يومًا'),
  'ساعة': ('ساعة واحدة', 'ساعتان', 'ساعات', 'ساعة'),
  'دقيقة': ('دقيقة واحدة', 'دقيقتان', 'دقائق', 'دقيقة'),
  'ثانية': ('ثانية واحدة', 'ثانيتين', 'ثوانٍ', 'ثانية'),
  'مرة': ('مرة واحدة', 'مرتان', 'مرات', 'مرة'),
  'محاولة': ('محاولة واحدة', 'محاولتان', 'محاولات', 'محاولة'),
  'رحلة': ('رحلة واحدة', 'رحلتان', 'رحلات', 'رحلة'),
  'مركبة': ('مركبة واحدة', 'مركبتان', 'مركبات', 'مركبة'),
  'ضعف': ('ضعف واحد', 'ضعفان', 'أضعاف', 'ضعفًا'),
  'مهمة': ('مهمة واحدة', 'مهمتان', 'مهام', 'مهمة'),
  'كابتن': ('كابتن واحد', 'كابتنين', 'كباتن', 'كابتنًا'),
  'موظف': ('موظف واحد', 'موظفان', 'موظفين', 'موظفًا'),
  'متر': ('متر واحد', 'متران', 'أمتار', 'مترًا'),
};

/// The [unit] is the singular; one that is not listed simply follows the number.
String countedText(int count, String unit) {
  final forms = arabicUnits[unit];
  if (forms == null) return '$count $unit';
  final (one, two, few, many) = forms;
  if (count == 0) return 'لا $few';
  if (count == 1) return one;
  if (count == 2) return two;
  return switch (count % 100) {
    0 || 1 || 2 => '$count $unit',
    >= 3 && <= 10 => '$count $few',
    _ => '$count $many',
  };
}
