// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class Vehicle {
  const Vehicle({required this.id, required this.captainId, required this.categoryId, required this.make, required this.model, required this.plate, required this.color, required this.seats, required this.status, required this.version, required this.manufactureYear});
  final String id;
  final String captainId;
  final String categoryId;
  final String make;
  final String model;
  final String plate;
  final String color;
  final int seats;
  final String status;
  final int version;
  final int manufactureYear;
  factory Vehicle.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("Vehicle", json);
    return Vehicle(
    id: json["id"] as String,
    captainId: json["captainId"] as String,
    categoryId: json["categoryId"] as String,
    make: json["make"] as String,
    model: json["model"] as String,
    plate: json["plate"] as String,
    color: json["color"] as String,
    seats: json["seats"] as int,
    status: json["status"] as String,
    version: json["version"] as int,
    manufactureYear: json["manufactureYear"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "id": id,
    "captainId": captainId,
    "categoryId": categoryId,
    "make": make,
    "model": model,
    "plate": plate,
    "color": color,
    "seats": seats,
    "status": status,
    "version": version,
    "manufactureYear": manufactureYear,
  };
    WireValidator.requireValid("Vehicle", json);
    return json;
  }
}

