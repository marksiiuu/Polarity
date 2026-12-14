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
}

