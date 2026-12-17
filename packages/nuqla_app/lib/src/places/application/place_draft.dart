import 'package:nuqla_api_client/nuqla_api_client.dart';

/// The place a rider is naming on the original 14, 15 or 16. The address comes
/// from a search, so both the editor and the search share this draft.
final class PlaceDraft {
  /// The screen of the editor; null while no place is edited.
  int? editor;
  SavedPlace? previous;
  Address? address;
  String? kind;

  bool get active => editor != null;

  void clear() {
    editor = null;
    previous = null;
    address = null;
    kind = null;
  }
}
