/// Reasons are configured as `code=label;code=label`, so staff can only pick known ones.
bool validReasons(Map<String, String> value) =>
    value.isNotEmpty &&
    value.length <= 32 &&
    value.entries.every(
      (e) => e.key.isNotEmpty && e.key.length <= 128 && e.key.trim() == e.key && e.value.trim().isNotEmpty,
    );

/// `code=label;code=label`, matching the server's configured reason codes.
Map<String, String> parseReasons(String raw) {
  final result = <String, String>{};
  for (final part in raw.split(';').where((p) => p.trim().isNotEmpty)) {
    final split = part.indexOf('=');
    if (split < 1 || result.containsKey(part.substring(0, split).trim()))
      throw ArgumentError('Invalid reassignment reasons');
    result[part.substring(0, split).trim()] = part.substring(split + 1).trim();
  }
  return result;
}
