// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class VehicleInput {
  const VehicleInput({required this.categoryId, required this.make, required this.model, required this.plate, required this.color, required this.seats, required this.manufactureYear});
  final String categoryId;
  final String make;
  final String model;
  final String plate;
  final String color;
  final int seats;
  final int manufactureYear;
  factory VehicleInput.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("VehicleInput", json);
    return VehicleInput(
    categoryId: json["categoryId"] as String,
    make: json["make"] as String,
    model: json["model"] as String,
    plate: json["plate"] as String,
    color: json["color"] as String,
    seats: json["seats"] as int,
    manufactureYear: json["manufactureYear"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "categoryId": categoryId,
    "make": make,
    "model": model,
    "plate": plate,
    "color": color,
    "seats": seats,
    "manufactureYear": manufactureYear,
  };
    WireValidator.requireValid("VehicleInput", json);
    return json;
  }
}

