import 'dart:convert';
import 'wire_schemas.dart';

/// Strict validation of the schema subset used by the versioned API.
final class WireValidator {
  static final _schemas = jsonDecode(wireSchemasJson) as Map<String, dynamic>;

  static void requireParameter(Map<String, dynamic> schema, Object? value, String name) {
    _visit(schema, value, 'parameter.' + name);
  }

  static void requireValid(String name, Map<String, dynamic> value) {
    final schema = _schemas[name] as Map<String, dynamic>?;
    if (schema == null) throw ArgumentError('Unknown contract: $name');
    _visit(schema, value, r'$');
  }

  static void _visit(Map<String, dynamic> schema, Object? value, String path) {
    Never fail(String code) => throw FormatException('$path: $code');
    if (schema.containsKey(r'$ref')) {
      _visit(_schemas[(schema[r'$ref'] as String).split('/').last]
          as Map<String, dynamic>, value, path);
      return;
    }
    switch (schema['type']) {
      case 'object':
        if (value is! Map<String, dynamic>) fail('type');
        final props = schema['properties'] as Map<String, dynamic>;
        for (final key in schema['required'] as List<dynamic>) {
          if (!value.containsKey(key)) fail('$key required');
        }
        for (final entry in value.entries) {
          if (!props.containsKey(entry.key)) fail(entry.key + ' unknown');
          _visit(props[entry.key] as Map<String, dynamic>, entry.value, path + '.' + entry.key);
        }
      case 'array':
        if (value is! List) fail('type');
        for (var i = 0; i < value.length; i++) {
          _visit(schema['items'] as Map<String,dynamic>, value[i], '$path[$i]');
        }
      case 'string':
        if (value is! String) fail('type');
        if (schema['enum'] is List && !(schema['enum'] as List).contains(value)) fail('enum');
        if (schema['pattern'] is String && !RegExp(schema['pattern'] as String).hasMatch(value)) fail('pattern');
        if (schema['minLength'] is int && value.length < (schema['minLength'] as int)) fail('minLength');
        if (schema['maxLength'] is int && value.length > (schema['maxLength'] as int)) fail('maxLength');
        switch (schema['format']) {
          case 'uuid':
            if (!RegExp(r'^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$').hasMatch(value)) fail('uuid');
          case 'date-time':
            final match = RegExp(r'^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})(?:\.\d{1,7})?(?:Z|[+-]\d{2}:\d{2})$').firstMatch(value);
            if (match == null || DateTime.tryParse(value) == null) fail('date-time');
            final year = int.parse(match[1]!); final month = int.parse(match[2]!); final day = int.parse(match[3]!);
            final date = DateTime.utc(year, month, day);
            if (year < 1 || date.year != year || date.month != month || date.day != day || int.parse(match[4]!) > 23 || int.parse(match[5]!) > 59 || int.parse(match[6]!) > 59) fail('date-time');
          case 'uri':
            final uri = Uri.tryParse(value);
            if (uri == null || !uri.hasScheme) fail('uri');
        }
      case 'integer':
        if (value is! int) fail('type');
        if (schema['format'] == 'int32' && (value < -2147483648 || value > 2147483647)) fail('int32');
        _range(schema,value,fail);
      case 'number':
        if (value is! num || !value.isFinite) fail('type');
        _range(schema,value,fail);
      case 'boolean':
        if (value is! bool) fail('type');
      default:
        throw StateError('Unsupported schema type: ' + schema['type'].toString());
    }
  }
  static void _range(Map<String,dynamic> schema,num value,Never Function(String) fail) {
    if (schema['minimum'] is num && value < (schema['minimum'] as num)) fail('minimum');
    if (schema['maximum'] is num && value > (schema['maximum'] as num)) fail('maximum');
  }
}
