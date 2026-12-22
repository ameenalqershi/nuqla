import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/copy_text.dart';
import '../../shared/money_text.dart';
import '../../shell/screen_shell.dart';
import '../settlement_text.dart';

/// Where to pay, how much, and the number that lets staff recognise the payment.
Future<void> showSettlementChannels(ScreenShell shell, BuildContext c, Settlement s) async {
  final channels = s.collectionChannels ?? const <CollectionChannel>[];
  if (channels.isEmpty && !owedToCaptain(s)) {
    shell.notice(c, 'طرق السداد غير متاحة الآن. تواصل مع الدعم.');
    return;
  }
  await showModalBottomSheet<void>(
    context: c,
    isScrollControlled: true,
    builder: (sheet) => Directionality(
      textDirection: TextDirection.rtl,
      child: SafeArea(
        child: ListView(
          shrinkWrap: true,
          children: [
            ListTile(
              title: Text(
                owedToCaptain(s)
                    ? 'لك ${moneyText(absoluteMoney(settlementDue(s)))}'
                    : 'سداد ${moneyText(settlementDue(s))}',
                style: const TextStyle(fontWeight: FontWeight.bold),
              ),
              subtitle: Text(
                [
                  ...settlementSteps(s),
                  owedToCaptain(s)
                      ? 'تدفع نقلة هذا المبلغ لك. اذكر رقم التسوية ${settlementNumber(s)} عند التواصل.'
                      : 'اذكر رقم التسوية ${settlementNumber(s)} عند السداد، واحتفظ بالسند حتى تظهر التسوية مدفوعة.',
                ].join('\n'),
              ),
            ),
            if (!owedToCaptain(s))
              for (final x in channels)
                ListTile(
                  leading: Icon(switch (x.method) {
                    'office' => Icons.storefront,
                    'wallet' => Icons.account_balance_wallet_outlined,
                    _ => Icons.send_outlined,
                  }),
                  title: Text(
                    x.method == 'office' ? x.name : '${x.method == 'wallet' ? 'محفظة' : 'حوالة'} • ${x.name}',
                  ),
                  subtitle: Text(
                    [
                      x.address,
                      x.hours,
                      x.beneficiary,
                      if (x.account != null) '\u2066${x.account}\u2069',
                    ].nonNulls.join('\n'),
                  ),
                  trailing: x.account == null
                      ? null
                      : IconButton(
                          key: ValueKey('settle-copy-${x.method}'),
                          tooltip: 'نسخ الرقم',
                          icon: const Icon(Icons.copy),
                          onPressed: () async {
                            final copied = await copyText(x.account!);
                            if (sheet.mounted) Navigator.pop(sheet);
                            if (c.mounted) shell.notice(c, copied ? 'نُسخ الرقم' : 'تعذر نسخ الرقم');
                          },
                        ),
                ),
          ],
        ),
      ),
    ),
  );
}
