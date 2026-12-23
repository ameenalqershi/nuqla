import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shell/row_icons.dart';
import '../audit_log_controller.dart';
import 'audit_filter_sheet.dart';

const _ink = Color(0xFF0B1B3B), _muted = Color(0xFF607586), _line = Color(0xFFE0E9ED), _teal = Color(0xFF00B59E);
const _dark = Color(0xFF006F79), _mint = Color(0xFFE6FAF7), _page = Color(0xFFF4F8FA);
const _shadow = BoxShadow(color: Color(0x140A263D), blurRadius: 12, offset: Offset(0, 4));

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
  static const _rowExtent = 76.0;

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
    child: ColoredBox(
      color: _page,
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

  Widget _bar() => SizedBox(
    height: 52,
    child: Row(
      children: [
        Expanded(
          child: Container(
            decoration: _card(14),
            child: TextField(
              key: const ValueKey('audit-search'),
              controller: _search,
              onChanged: _typed,
              onSubmitted: _find,
              textInputAction: TextInputAction.search,
              maxLength: 80,
              style: auditStyle(15, FontWeight.w500, _ink),
              decoration: InputDecoration(
                counterText: '',
                border: InputBorder.none,
                contentPadding: const EdgeInsets.symmetric(vertical: 16),
                hintText: 'ابحث باسم الموظف أو العملية أو المرجع',
                hintStyle: auditStyle(13, FontWeight.w500, _muted),
                prefixIcon: const Icon(Icons.search, color: _muted, size: 22),
                suffixIcon: _search.text.isEmpty
                    ? null
                    : IconButton(
                        key: const ValueKey('audit-search-clear'),
                        tooltip: 'مسح البحث',
                        icon: const Icon(Icons.close, color: _muted, size: 20),
                        onPressed: () {
                          _search.clear();
                          setState(() {});
                          _top();
                          audit.load(audit.query.copyWith(text: ''));
                        },
                      ),
              ),
            ),
          ),
        ),
        const SizedBox(width: 10),
        Semantics(
          button: true,
          label: audit.query.narrowed ? 'تصفية السجل، ${audit.query.count} مفعلة' : 'تصفية السجل',
          child: InkWell(
            key: const ValueKey('audit-filter'),
            borderRadius: BorderRadius.circular(14),
            onTap: _filter,
            child: Container(
              width: 52,
              height: 52,
              decoration: _card(14),
              child: Stack(
                alignment: Alignment.center,
                children: [
                  const Icon(Icons.tune, color: _dark, size: 22),
                  if (audit.query.narrowed)
                    Positioned(
                      top: 7,
                      left: 7,
                      child: Container(
                        width: 17,
                        height: 17,
                        alignment: Alignment.center,
                        decoration: const BoxDecoration(color: _teal, shape: BoxShape.circle),
                        child: Text('${audit.query.count}', style: auditStyle(11, FontWeight.w700, Colors.white)),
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
              style: auditStyle(12, FontWeight.w500, _muted),
            ),
          ),
          TextButton(
            key: const ValueKey('audit-clear'),
            onPressed: _clear,
            style: TextButton.styleFrom(
              minimumSize: const Size(0, 28),
              padding: const EdgeInsets.symmetric(horizontal: 8),
            ),
            child: Text('مسح التصفية', style: auditStyle(12, FontWeight.w700, _dark)),
          ),
        ],
      ),
    );
  }

  Widget _list() {
    final rows = audit.rows;
    return RefreshIndicator(
      color: _teal,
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

  Widget _row(AuditEvent e) {
    final title = auditTitle(e), note = '${e.actorDisplayName} • ${auditTime(e.occurredAt)}';
    return Semantics(
      button: true,
      label: '$title، $note',
      excludeSemantics: true,
      child: InkWell(
        key: ValueKey('audit-row-${e.id}'),
        borderRadius: BorderRadius.circular(16),
        onTap: () => widget.onOpen(context, e),
        child: Container(
          height: 65,
          decoration: _card(16),
          child: Stack(
            children: [
              Positioned(
                right: 12,
                top: 13.5,
                child: Container(
                  width: 38,
                  height: 38,
                  decoration: BoxDecoration(color: _mint, borderRadius: BorderRadius.circular(12)),
                  child: Icon(subjectIcons[auditSubject(e.action)], color: _dark, size: 20),
                ),
              ),
              Positioned(
                left: 56,
                width: 234,
                top: 12,
                child: Text(
                  title,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: auditStyle(17, FontWeight.w700, _ink),
                ),
              ),
              Positioned(
                left: 56,
                width: 234,
                top: 35,
                child: Text(
                  note,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: auditStyle(12, FontWeight.w500, _muted),
                ),
              ),
              const Positioned(left: 15, top: 23.5, child: Icon(Icons.chevron_left, color: _muted, size: 18)),
            ],
          ),
        ),
      ),
    );
  }

  /// What follows the last row: the next page on its way, why it did not come, or the end.
  Widget _end(int shown) {
    if (audit.listError != null) {
      return _message(audit.listError!, action: ('إعادة المحاولة', shown == 0 ? () => audit.load() : audit.more));
    }
    if (audit.loading || !audit.loaded) {
      return const Padding(
        padding: EdgeInsets.symmetric(vertical: 18),
        child: Center(
          child: SizedBox(width: 26, height: 26, child: CircularProgressIndicator(strokeWidth: 2.6, color: _teal)),
        ),
      );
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
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 14),
      child: Text(
        shown == 1 ? 'نهاية السجل • حدث واحد' : 'نهاية السجل • $shown حدثًا',
        key: const ValueKey('audit-end'),
        textAlign: TextAlign.center,
        style: auditStyle(12, FontWeight.w500, _muted),
      ),
    );
  }

  void _reset() {
    _search.clear();
    _top();
    audit.load(const AuditQuery());
  }

  Widget _message(String text, {(String, VoidCallback)? action}) => Container(
    margin: const EdgeInsets.only(top: 4),
    padding: const EdgeInsets.fromLTRB(16, 16, 16, 12),
    decoration: _card(16),
    child: Column(
      children: [
        Text(
          text,
          key: const ValueKey('audit-message'),
          textAlign: TextAlign.center,
          style: auditStyle(15, FontWeight.w700, _ink),
        ),
        if (action != null)
          TextButton(
            key: const ValueKey('audit-message-action'),
            onPressed: action.$2,
            child: Text(action.$1, style: auditStyle(14, FontWeight.w700, _dark)),
          ),
      ],
    ),
  );

  static BoxDecoration _card(double radius) => BoxDecoration(
    color: Colors.white,
    borderRadius: BorderRadius.circular(radius),
    border: Border.all(width: .7, color: _line),
    boxShadow: const [_shadow],
  );
}
