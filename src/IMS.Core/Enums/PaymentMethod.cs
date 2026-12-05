namespace IMS.Core.Enums;

/// <summary>How a payment was made (plan §5.4).</summary>
public enum PaymentMethod
{
    Cash = 1,
    BankTransfer = 2,
    Cheque = 3,
    Online = 4
}
