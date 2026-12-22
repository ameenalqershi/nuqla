final _letter = RegExp(r'\p{L}', unicode: true);
final _email = RegExp(r'^[^@\s]+@[^@\s.]+(\.[^@\s.]+)+$');

/// The service asks for the same: two characters and at least one letter.
bool isPersonName(String text) => text.length >= 2 && _letter.hasMatch(text);

/// An address someone can write to, such as name@example.com.
bool isEmailAddress(String text) => _email.hasMatch(text);
