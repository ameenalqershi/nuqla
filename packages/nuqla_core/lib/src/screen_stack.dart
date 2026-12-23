import 'package:flutter/widgets.dart';

/// Tells the open screens when a page above them closes, and knows the order they were opened in.
class ScreenStack extends RouteObserver<PageRoute<void>> {
  final _open = <PageRoute<void>>[];

  /// The screens from the first one to [page], [page] included.
  List<PageRoute<void>> upTo(PageRoute<void> page) {
    final at = _open.indexOf(page);
    // A page that is closing is no longer in the list, and still fades away.
    return [...at < 0 ? _open : _open.take(at), page];
  }

  @override
  void didPush(Route<dynamic> route, Route<dynamic>? previousRoute) {
    super.didPush(route, previousRoute);
    if (route is PageRoute<void>) _open.add(route);
  }

  @override
  void didPop(Route<dynamic> route, Route<dynamic>? previousRoute) {
    super.didPop(route, previousRoute);
    _open.remove(route);
  }

  @override
  void didRemove(Route<dynamic> route, Route<dynamic>? previousRoute) {
    super.didRemove(route, previousRoute);
    _open.remove(route);
  }

  @override
  void didReplace({Route<dynamic>? newRoute, Route<dynamic>? oldRoute}) {
    super.didReplace(newRoute: newRoute, oldRoute: oldRoute);
    final at = _open.indexWhere((page) => page == oldRoute);
    if (at < 0) return;
    if (newRoute is PageRoute<void>) {
      _open[at] = newRoute;
    } else {
      _open.removeAt(at);
    }
  }
}
