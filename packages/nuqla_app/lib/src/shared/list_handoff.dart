import 'list_filter.dart';

/// A filter that one screen chose for the list another screen is about to
/// show. It is used once, so a later visit shows the whole list again.
final class ListHandoff {
  ListFilter? _trips, _tickets, _captains;

  void toTrips(ListFilter filter) => _trips = filter;
  void toTickets(ListFilter filter) => _tickets = filter;
  void toCaptains(ListFilter filter) => _captains = filter;

  ListFilter? takeTrips() {
    final filter = _trips;
    _trips = null;
    return filter;
  }

  ListFilter? takeTickets() {
    final filter = _tickets;
    _tickets = null;
    return filter;
  }

  ListFilter? takeCaptains() {
    final filter = _captains;
    _captains = null;
    return filter;
  }

  void clear() {
    _trips = null;
    _tickets = null;
    _captains = null;
  }
}
