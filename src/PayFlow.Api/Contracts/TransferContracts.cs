using System.ComponentModel.DataAnnotations;

namespace PayFlow.Api.Contracts;

public sealed record TransferRequest(
    [param: NonEmptyGuid] Guid DestinationWalletId,
    [param: Range(typeof(decimal), "0.01", "1000000000", ErrorMessage = "Amount must be between 0.01 and 1,000,000,000.")] decimal Amount,
    [param: Required, StringLength(3, MinimumLength = 3)] string Currency = "NGN");

public sealed record TransferResponse(
    Guid TransferId,
    decimal Amount,
    string Currency,
    decimal NewBalance,
    DateTimeOffset CreatedAt);
