using IMS.Core.Exceptions;

namespace IMS.Service.Masters;

/// <summary>
/// Field rules shared by the supplier/customer screens, the services and the Excel import.
/// Every message returned here is safe to show to the user.
/// </summary>
public static class PartyValidation
{
    public const int MaxCodeLength = 50;
    public const int MaxNameLength = 200;
    public const int MaxPhoneLength = 30;
    public const int MaxEmailLength = 200;
    public const int MaxAddressLength = 500;
    public const int MaxTaxNoLength = 50;
    public const int MaxPaymentTermsDays = 365;

    public static string Code(string? value, string label)
    {
        var code = (value ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(code))
        {
            throw new BusinessException($"The {label} code is required.");
        }

        if (code.Length > MaxCodeLength)
        {
            throw new BusinessException($"The {label} code cannot exceed {MaxCodeLength} characters.");
        }

        return code;
    }

    public static string Name(string? value, string label)
    {
        var name = (value ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new BusinessException($"The {label} name is required.");
        }

        if (name.Length > MaxNameLength)
        {
            throw new BusinessException($"The {label} name cannot exceed {MaxNameLength} characters.");
        }

        return name;
    }

    public static string? Phone(string? value)
    {
        var phone = Trimmed(value);

        if (phone is not null && phone.Length > MaxPhoneLength)
        {
            throw new BusinessException($"The phone number cannot exceed {MaxPhoneLength} characters.");
        }

        return phone;
    }

    public static string? Email(string? value)
    {
        var email = Trimmed(value);

        if (email is null)
        {
            return null;
        }

        var at = email.IndexOf('@');

        if (email.Length > MaxEmailLength ||
            at <= 0 ||
            at != email.LastIndexOf('@') ||
            at == email.Length - 1 ||
            email.Contains(' ') ||
            !email.Contains('.'))
        {
            throw new BusinessException($"The email address '{email}' is not valid.");
        }

        return email;
    }

    public static string? Address(string? value)
    {
        var address = Trimmed(value);

        if (address is not null && address.Length > MaxAddressLength)
        {
            throw new BusinessException($"The address cannot exceed {MaxAddressLength} characters.");
        }

        return address;
    }

    public static string? TaxNo(string? value)
    {
        var taxNo = Trimmed(value);

        if (taxNo is not null && taxNo.Length > MaxTaxNoLength)
        {
            throw new BusinessException($"The tax number cannot exceed {MaxTaxNoLength} characters.");
        }

        return taxNo;
    }

    public static void PaymentTerms(int days)
    {
        if (days is < 0 or > MaxPaymentTermsDays)
        {
            throw new BusinessException(
                $"Payment terms must be between 0 and {MaxPaymentTermsDays} days.");
        }
    }

    public static void Amount(decimal value, string label)
    {
        if (value < 0)
        {
            throw new BusinessException($"The {label} cannot be negative.");
        }
    }

    public static string? Trimmed(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }
}
