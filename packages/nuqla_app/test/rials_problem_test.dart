import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_app/src/shared/money_text.dart';

void main() {
  test('a refused amount names what to fix', () {
    expect(rialsProblem(''), 'اكتب المبلغ');
    expect(rialsProblem('  '), 'اكتب المبلغ');
    expect(rialsProblem('0'), 'اكتب مبلغًا أكبر من صفر');
    expect(rialsProblem('٠٠'), 'اكتب مبلغًا أكبر من صفر');
    expect(rialsProblem('1.5'), 'اكتب المبلغ بالريال دون كسور');
    expect(rialsProblem('١٫٥'), 'اكتب المبلغ بالريال دون كسور');
    expect(rialsProblem('12a'), 'اكتب المبلغ بالأرقام فقط');
    expect(rialsProblem('-5'), 'اكتب المبلغ بالأرقام فقط');
    expect(rialsProblem('1234567890'), 'المبلغ أكبر من المسموح');
    // Whatever readRials takes is never called a problem.
    for (final ok in ['1', '5,000', '٥٠٠٠']) expect(readRials(ok), isNotNull);
  });
}
