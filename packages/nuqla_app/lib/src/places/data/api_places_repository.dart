import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../domain/places_repository.dart';

final class ApiPlacesRepository implements PlacesRepository {
  ApiPlacesRepository(this.api);
  final NuqlaClient api;
  @override
  Future<SavedPlacePage> list({String? cursor}) => api.listPlaces(cursor: cursor, limit: 25);
  @override
  Future<SavedPlace> save(SavePlace input, String requestKey) => api.savePlace(body: input, idempotencyKey: requestKey);
  @override
  Future<SavedPlace> update(SavedPlace previous, SavePlace input) => api.updatePlace(body: input, id: previous.id, ifMatch: '${previous.version}');
  @override
  Future<void> delete(SavedPlace place) => api.deletePlace(id: place.id, ifMatch: '${place.version}');
}
