// Generated transport model. Do not hand-edit.
import '../wire_validator.dart';
final class TripVehicle {
  const TripVehicle({required this.make, required this.model, required this.color, required this.plate, required this.categoryName, required this.seats});
  final String make;
  final String model;
  final String color;
  final String plate;
  final String categoryName;
  final int seats;
  factory TripVehicle.fromJson(Map<String, dynamic> json) {
    WireValidator.requireValid("TripVehicle", json);
    return TripVehicle(
    make: json["make"] as String,
    model: json["model"] as String,
    color: json["color"] as String,
    plate: json["plate"] as String,
    categoryName: json["categoryName"] as String,
    seats: json["seats"] as int,
  );
  }
  Map<String, dynamic> toJson() {
    final json = <String,dynamic>{
    "make": make,
    "model": model,
    "color": color,
    "plate": plate,
    "categoryName": categoryName,
    "seats": seats,
  };
    WireValidator.requireValid("TripVehicle", json);
    return json;
  }
}

