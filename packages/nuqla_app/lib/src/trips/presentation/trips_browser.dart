import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../../shared/list_filter.dart';
import '../../shared/live_list.dart';
import '../trip_history_controller.dart';

/// Every trip on the original control 3, under its drawn filter button and state choices:
/// a search field above rows drawn as the original rows are, read page by page as they scroll.
class TripsBrowser extends StatefulWidget {
  const TripsBrowser({
    super.key,
    required this.trips,
    required this.rowKeys,
    required this.title,
    required this.icon,
    required this.onOpen,
  });
  final TripHistoryController trips;

  /// The original ids of the drawn rows, which the first rows of the list keep.
  final List<String> rowKeys;
  final String Function(Trip) title;
  final IconData? Function(Trip) icon;
  final Future<void> Function(BuildContext, Trip) onOpen;

  @override
  State<TripsBrowser> createState() => _TripsBrowserState();
}

class _TripsBrowserState extends State<TripsBrowser> {
  late final _search = TextEditingController(text: trips.filter.query ?? '');
  final _focus = FocusNode();
  final _scroll = ScrollController();
  Timer? _typing;
  String? _firstId;

  TripHistoryController get trips => widget.trips;

  @override
  void initState() {
    super.initState();
    _firstId = trips.rows.firstOrNull?.id;
    _scroll.addListener(_nearEnd);
    trips.addListener(_changed);
  }

  @override
  void dispose() {
    trips.removeListener(_changed);
    _typing?.cancel();
    _search.dispose();
    _focus.dispose();
    _scroll.dispose();
    super.dispose();
  }

  void _changed() {
    // The original filter 62 and the drawn choices change the search too; the field follows them.
    final query = trips.filter.query ?? '';
    if (!_focus.hasFocus && _search.text.trim() != query) _search.text = query;
    final rows = trips.rows, was = _firstId;
    _firstId = rows.firstOrNull?.id;
    if (was == null || _firstId == was || !_scroll.hasClients || _scroll.offset <= 0) return;
    // Newer trips came in above: the rows in view stay where they are.
    final above = rows.indexWhere((t) => t.id == was);
    if (above > 0) _scroll.jumpTo(_scroll.offset + above * listRowExtent);
  }

  void _nearEnd() {
    if (!mounted || !_scroll.hasClients || !trips.hasMore || trips.moreError != null) return;
    final at = _scroll.position;
    if (at.hasContentDimensions && at.extentAfter < 400) trips.more();
  }

  void _typed(String text) {
    setState(() {});
    _typing?.cancel();
    _typing = Timer(const Duration(milliseconds: 450), () => _find(text));
  }

  /// A single letter is not a search yet.
  void _find(String text) {
    _typing?.cancel();
    final words = text.trim().replaceAll(RegExp(r'\s+'), ' ');
    if (words.length == 1 || words == (trips.filter.query ?? '')) return;
    _load(trips.filter.copy()..query = words.isEmpty ? null : words);
  }

  void _load(ListFilter filter) {
    if (_scroll.hasClients) _scroll.jumpTo(0);
    unawaited(trips.load(filter));
  }

  @override
  Widget build(BuildContext context) => Directionality(
    textDirection: TextDirection.rtl,
    child: ColoredBox(
      color: listPage,
      child: ListenableBuilder(
        listenable: trips,
        builder: (context, _) => Column(
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(20, 2, 20, 0),
              child: SizedBox(
                height: 50,
                child: Focus(
                  focusNode: _focus,
                  child: ListSearchField(
                    fieldKey: 'trips-search',
                    controller: _search,
                    hint: 'ابحث برقم الرحلة أو اسم الراكب أو الكابتن أو هاتفه',
                    onChanged: _typed,
                    onSubmitted: _find,
                    onClear: () {
                      _search.clear();
                      setState(() {});
                      _load(trips.filter.copy()..query = null);
                    },
                  ),
                ),
              ),
            ),
            Expanded(child: _list()),
          ],
        ),
      ),
    ),
  );

  Widget _list() {
    final rows = trips.rows;
    return RefreshIndicator(
      color: listTeal,
      onRefresh: () => trips.load(trips.filter.copy()),
      child: ListView.builder(
        key: const ValueKey('trips-list'),
        controller: _scroll,
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.fromLTRB(20, 11, 20, 28),
        itemCount: rows.length + 1,
        itemBuilder: (context, index) => index < rows.length
            ? Padding(padding: const EdgeInsets.only(bottom: 11), child: _row(index, rows[index]))
            : _end(rows.length),
      ),
    );
  }

  Widget _row(int index, Trip trip) => ListRowCard(
    key: ValueKey(index < widget.rowKeys.length ? widget.rowKeys[index] : 'trips-row-${trip.id}'),
    icon: widget.icon(trip),
    title: widget.title(trip),
    note: '${trip.pickup.label} ← ${trip.destination.label}',
    onTap: () => widget.onOpen(context, trip),
  );

  /// What follows the last row: the next page on its way, why it did not come, or the end.
  Widget _end(int shown) {
    final x = trips;
    if (shown == 0 && x.error != null && !x.busy) {
      return ListMessage(
        prefix: 'trips',
        text: 'تعذر تحميل الرحلات',
        detail: x.error,
        action: ('إعادة المحاولة', () => _load(x.filter.copy())),
      );
    }
    if (x.moreError != null) {
      return ListMessage(prefix: 'trips', text: x.moreError!, action: ('إعادة المحاولة', x.more));
    }
    // Words, not a spinner: the screen stays still while the server answers.
    if (x.listing)
      return ListEndLine(
        key: const ValueKey('trips-loading'),
        text: shown == 0 ? 'جارٍ تحميل الرحلات' : 'جارٍ تحميل المزيد',
      );
    if (x.hasMore) {
      WidgetsBinding.instance.addPostFrameCallback((_) => _nearEnd());
      return const SizedBox(height: 62);
    }
    if (shown == 0) {
      final narrowed = x.filter.summary(tripStates, '').isNotEmpty;
      return ListMessage(
        prefix: 'trips',
        text: narrowed ? 'لا توجد رحلات تطابق البحث أو التصفية' : 'لا توجد رحلات بعد',
        action: narrowed
            ? (
                'عرض كل الرحلات',
                () {
                  _search.clear();
                  _load(ListFilter());
                },
              )
            : null,
      );
    }
    return ListEndLine(
      key: const ValueKey('trips-end'),
      text: 'نهاية القائمة • ${countText(shown, 'رحلة واحدة', 'رحلتان', 'رحلات', 'رحلة')}',
    );
  }
}
