namespace Polarity.infrastructure.services
{
    public static class ContactValidator
    {
        public static string? NormalizeOrThrow(string? contactNumber)
        {
            if (string.IsNullOrWhiteSpace(contactNumber))
                return null;

            string trimmed = contactNumber.Trim();
            if (trimmed.Length != 11 || !trimmed.All(char.IsDigit))
                throw new BusinessRuleException("Contact number must be exactly 11 digits (numbers only).");

            return trimmed;
        }
    }

    public static class PersonNameValidator
    {
        public static bool IsAllowedChar(char c) =>
            char.IsLetter(c) || c is ' ' or '.' or '-' or '\'';

        public static string NormalizeOrThrow(string? fullName, string fieldName = "Full name")
        {
            if (string.IsNullOrWhiteSpace(fullName))
                throw new BusinessRuleException($"{fieldName} is required.");

            string trimmed = fullName.Trim();
            if (!trimmed.Any(char.IsLetter) || !trimmed.All(IsAllowedChar))
                throw new BusinessRuleException($"{fieldName} must contain letters only (numbers are not allowed).");

            return trimmed;
        }
    }
}

