import 'package:nuqla_api_client/nuqla_api_client.dart';

/// The cities and vehicle categories that staff may choose from.
final class ServiceCatalog {
  const ServiceCatalog(this._api);

  /// Null while nobody is signed in.
  final NuqlaClient? Function() _api;

  bool get available => _api() != null;

  Future<List<City>> cities() async => (await _api()!.listCities(limit: 100)).items;

  Future<List<VehicleCategory>> categories() async => (await _api()!.listCategories(limit: 100)).items;
}
