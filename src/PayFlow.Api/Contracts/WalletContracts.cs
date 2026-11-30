namespace PayFlow.Api.Contracts;

public sealed record CreateWalletRequest(string Currency = "NGN");

public sealed record WalletResponse(Guid Id, Guid UserId, string Currency, decimal Balance);
