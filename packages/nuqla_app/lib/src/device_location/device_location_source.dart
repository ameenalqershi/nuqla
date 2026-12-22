import 'package:flutter/services.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';

/// No location data is cached on disk. Sequence uses the original
/// observation's UTC epoch milliseconds, which remains increasing after
/// process restart and never invents a timestamp for a cached observation.
abstract interface class DeviceLocationSource {
  Future<bool> authorize();
  Future<LocationUpdate> read();
  Future<void> cancel();
}

/// A source that can open the phone's own page for allowing or switching on the location.
abstract interface class LocationSettingsSource {
  Future<bool> openSettings();
}

abstract interface class BackgroundTripLocationSource implements DeviceLocationSource {
  Future<bool> startTripTracking(DateTime expiresAt);
  Future<bool> tripTrackingActive();
  Future<void> stopTripTracking();
}

final class AndroidDeviceLocationSource implements BackgroundTripLocationSource {
  const AndroidDeviceLocationSource();
  static const channel = MethodChannel('nuqla/captain/location');
  @override
  Future<bool> authorize() async => await channel.invokeMethod<bool>('authorize') == true;
  @override
  Future<LocationUpdate> read() async {
    final raw = await channel.invokeMapMethod<String,dynamic>('read');
    if (raw == null) throw StateError('No device fix');
    final time = raw['timeMillis'] as int;
    return LocationUpdate(point:GeoPoint(latitude:(raw['latitude'] as num).toDouble(),
        longitude:(raw['longitude'] as num).toDouble()),
      recordedAt:DateTime.fromMillisecondsSinceEpoch(time,isUtc:true),
      accuracyMeters:(raw['accuracy'] as num).toDouble(),sequence:time,
      headingDegrees:(raw['bearing'] as num?)?.toDouble(),
      speedMetersPerSecond:(raw['speed'] as num?)?.toDouble());
  }
  @override
  Future<void> cancel() async { await channel.invokeMethod<void>('cancel'); }
  @override
  Future<bool> startTripTracking(DateTime expiresAt) async =>
      await channel.invokeMethod<bool>('startTripTracking',{
        'expiresAt':expiresAt.millisecondsSinceEpoch,
      })==true;
  @override
  Future<bool> tripTrackingActive() async =>
      await channel.invokeMethod<bool>('tripTrackingActive')==true;
  @override
  Future<void> stopTripTracking() async {
    await channel.invokeMethod<void>('stopTripTracking');
  }

}

/// Explicit qualification settings; must be less than the server's presence,
/// meter gap and accuracy limits. The deployment owner supplies them, not
/// the client. The bounded collector never overlaps requests.
final class CaptainLocationPolicy {
  CaptainLocationPolicy({required this.interval,required this.maximumAge,required this.maximumAccuracyMeters,this.allowBackgroundTripTracking=false}) {
    if (interval < const Duration(seconds:2) || interval > const Duration(seconds:20) ||
        maximumAge < interval || maximumAge > const Duration(seconds:30) ||
        !maximumAccuracyMeters.isFinite || maximumAccuracyMeters <= 0 || maximumAccuracyMeters > 100) {
      throw ArgumentError('Invalid explicit foreground GPS policy');
    }
  }
  final Duration interval,maximumAge;
  final double maximumAccuracyMeters;
  final bool allowBackgroundTripTracking;
}
