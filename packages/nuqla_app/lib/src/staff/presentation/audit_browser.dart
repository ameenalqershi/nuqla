import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/row_icons.dart';
import '../audit_log_controller.dart';
import '../../shared/live_list.dart';
import 'audit_filter_sheet.dart';

/// The whole audit log on the original control 24: a search field and a filter
/// button above rows drawn as the original rows are, read page by page as they scroll.
class AuditBrowser extends StatefulWidget {
  const AuditBrowser({super.key, required this.audit, required this.onOpen});
  final AuditLogController audit;
  final void Function(BuildContext context, AuditEvent event) onOpen;

  @override
  State<AuditBrowser> createState() => _AuditBrowserState();
}

class _AuditBrowserState extends State<AuditBrowser> {
  late final _search = TextEditingController(text: widget.audit.query.text);
  final _scroll = ScrollController();
  Timer? _typing;

  AuditLogController get audit => widget.audit;

  /// The newest row shown, to keep the rows in view where they are when newer ones arrive above.
  String? _firstId;
  static const _rowExtent = listRowExtent;

  @override
  void initState() {
    super.initState();
    _firstId = audit.rows.isEmpty ? null : audit.rows.first.id;
    _scroll.addListener(_nearEnd);
    audit.addListener(_moved);
  }

  void _moved() {
    final rows = audit.rows, was = _firstId;
    _firstId = rows.isEmpty ? null : rows.first.id;
    if (was == null || _firstId == was || !_scroll.hasClients || _scroll.offset <= 0) return;
    final above = rows.indexWhere((r) => r.id == was);
    if (above > 0) _scroll.jumpTo(_scroll.offset + above * _rowExtent);
  }

  /// Reads the next page while the last rows are still a little below the screen.
  void _nearEnd() {
    if (!mounted || !_scroll.hasClients || !audit.hasMore) return;
    final at = _scroll.position;
    if (at.hasContentDimensions && at.extentAfter < 400) audit.more();
  }

  @override
  void dispose() {
    audit.removeListener(_moved);
    _typing?.cancel();
    _search.dispose();
    _scroll.dispose();
    super.dispose();
  }

  /// Typing waits for a pause before it asks; a single letter is not a search yet.
  void _typed(String text) {
    setState(() {});
    _typing?.cancel();
    _typing = Timer(const Duration(milliseconds: 450), () => _find(text));
  }

  void _find(String text) {
    _typing?.cancel();
    final words = text.trim();
    if (words.length == 1 || words == audit.query.text.trim()) return;
    _top();
    audit.load(audit.query.copyWith(text: words));
  }

  void _top() {
    if (_scroll.hasClients) _scroll.jumpTo(0);
  }

  Future<void> _filter() async {
    final chosen = await chooseAuditFilter(context, audit.query);
    if (chosen == null || !mounted) return;
    _top();
    await audit.load(chosen.copyWith(text: _search.text.trim().length == 1 ? '' : _search.text.trim()));
  }

  void _clear() {
    _top();
    audit.load(audit.query.cleared);
  }

  @override
  Widget build(BuildContext context) => Directionality(
    textDirection: TextDirection.rtl,
    child: Covers(
      child: ListenableBuilder(
        listenable: audit,
        builder: (context, _) => Column(
          children: [
            Padding(padding: const EdgeInsets.fromLTRB(20, 5, 20, 0), child: _bar()),
            if (audit.query.narrowed) _summary(),
            Expanded(child: _list()),
          ],
        ),
      ),
    ),
  );

  Glass get _glass => Glass.of(context);

  Widget _bar() => SizedBox(
    height: 52,
    child: Row(
      children: [
        Expanded(
          child: ListSearchField(
            fieldKey: 'audit-search',
            controller: _search,
            hint: 'ابحث باسم الموظف أو العملية أو المرجع',
            onChanged: _typed,
            onSubmitted: _find,
            onClear: () {
              _search.clear();
              setState(() {});
              _top();
              audit.load(audit.query.copyWith(text: ''));
            },
          ),
        ),
        const SizedBox(width: 10),
        Semantics(
          button: true,
          label: audit.query.narrowed ? 'تصفية السجل، ${audit.query.count} مفعلة' : 'تصفية السجل',
          child: InkWell(
            key: const ValueKey('audit-filter'),
            borderRadius: BorderRadius.circular(17),
            onTap: _filter,
            child: Container(
              width: 52,
              height: 52,
              decoration: GlassBox(_glass, kind: GlassKind.field, radius: 17),
              child: Stack(
                alignment: Alignment.center,
                children: [
                  Icon(Icons.tune_rounded, color: _glass.accent, size: 22),
                  if (audit.query.narrowed)
                    Positioned(
                      top: 7,
                      left: 7,
                      child: Container(
                        width: 17,
                        height: 17,
                        alignment: Alignment.center,
                        decoration: BoxDecoration(color: _glass.accent, shape: BoxShape.circle),
                        child: Text(
                          '${audit.query.count}',
                          style: _glass.words(11, strong: true, color: _glass.onAccent),
                        ),
                      ),
                    ),
                ],
              ),
            ),
          ),
        ),
      ],
    ),
  );

  Widget _summary() {
    final q = audit.query;
    final parts = [
      for (final i in q.kinds.toList()..sort()) auditKinds[i].$1,
      if (q.period != AuditPeriod.all) auditPeriodText(q),
    ];
    return Padding(
      padding: const EdgeInsets.fromLTRB(20, 8, 20, 0),
      child: Row(
        children: [
          Expanded(
            child: Text(
              parts.join(' • '),
              key: const ValueKey('audit-summary'),
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: _glass.words(12.5, color: _glass.quiet),
            ),
          ),
          TextButton(
            key: const ValueKey('audit-clear'),
            onPressed: _clear,
            style: TextButton.styleFrom(
              minimumSize: const Size(0, 28),
              padding: const EdgeInsets.symmetric(horizontal: 8),
            ),
            child: Text('مسح التصفية', style: _glass.words(12.5, strong: true, color: _glass.accent)),
          ),
        ],
      ),
    );
  }

  Widget _list() {
    final rows = audit.rows;
    return RefreshIndicator(
      onRefresh: () => audit.load(),
      child: ListView.builder(
        key: const ValueKey('audit-list'),
        controller: _scroll,
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.fromLTRB(20, 11, 20, 28),
        itemCount: rows.length + 1,
        itemBuilder: (context, index) => index < rows.length
            ? Padding(padding: const EdgeInsets.only(bottom: 11), child: _row(rows[index]))
            : _end(rows.length),
      ),
    );
  }

  Widget _row(AuditEvent e) => ListRowCard(
    key: ValueKey('audit-row-${e.id}'),
    icon: subjectIcons[auditSubject(e.action)],
    title: auditTitle(e),
    note: '${e.actorDisplayName} • ${auditTime(e.occurredAt)}',
    onTap: () => widget.onOpen(context, e),
  );

  /// What follows the last row: the next page on its way, why it did not come, or the end.
  Widget _end(int shown) {
    if (audit.listError != null) {
      return _message(audit.listError!, action: ('إعادة المحاولة', shown == 0 ? () => audit.load() : audit.more));
    }
    if (audit.loading || !audit.loaded) {
      return const ListSpinner();
    }
    if (audit.hasMore) {
      // The end is near: once laid out, the next page is read if it is still in reach.
      WidgetsBinding.instance.addPostFrameCallback((_) => _nearEnd());
      return const SizedBox(height: 62);
    }
    if (shown == 0) {
      final searched = audit.query.text.isNotEmpty || audit.query.narrowed;
      return _message(
        searched ? 'لا توجد أحداث تطابق البحث أو التصفية' : 'لا توجد أحداث في السجل بعد',
        action: searched ? ('مسح البحث والتصفية', _reset) : null,
      );
    }
    return ListEndLine(
      key: const ValueKey('audit-end'),
      text: 'نهاية السجل • ${countText(shown, 'حدث واحد', 'حدثان', 'أحداث', 'حدثًا')}',
    );
  }

  void _reset() {
    _search.clear();
    _top();
    audit.load(const AuditQuery());
  }

  Widget _message(String text, {(String, VoidCallback)? action}) =>
      ListMessage(prefix: 'audit', text: text, action: action);
}
