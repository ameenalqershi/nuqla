import 'package:nuqla_api_client/nuqla_api_client.dart';

abstract interface class PlacesRepository {
  Future<SavedPlacePage> list({String? cursor});
  Future<SavedPlace> save(SavePlace input, String requestKey);
  Future<SavedPlace> update(SavedPlace previous, SavePlace input);
  Future<void> delete(SavedPlace place);
}
