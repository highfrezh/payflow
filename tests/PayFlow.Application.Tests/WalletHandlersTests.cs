using PayFlow.Application.Common;
using PayFlow.Application.Tests.Fakes;
using PayFlow.Application.Wallets;
using PayFlow.Domain.Common;
using PayFlow.Domain.Entities;
using PayFlow.Domain.ValueObjects;
using Xunit;

namespace PayFlow.Application.Tests;

public class WalletHandlersTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private readonly InMemoryWalletRepository _wallets = new();
    private readonly TrackingUnitOfWork _unitOfWork = new();
    private readonly TestIdGenerator _ids = new();
    private readonly FixedTimeProvider _clock = new(Now);

    [Fact]
    public async Task CreateWallet_creates_empty_wallet_when_user_has_none()
    {
        var handler = new CreateWalletHandler(_wallets, _unitOfWork, _ids, _clock);
        var userId = Guid.NewGuid();

        var result = await handler.HandleAsync(new CreateWalletCommand(userId, "NGN"));

        Assert.Equal(userId, result.UserId);
        Assert.Equal("NGN", result.Currency);
        Assert.Equal(0m, result.Balance);

        var saved = await _wallets.GetByUserIdAsync(userId, default);
        Assert.NotNull(saved);
        Assert.Equal(0L, saved.Balance.Kobo);
    }

    [Fact]
    public async Task CreateWallet_throws_ConflictException_when_user_already_has_wallet()
    {
        var userId = Guid.NewGuid();
        var existing = Wallet.Create(Guid.NewGuid(), userId, Currency.NGN);
        _wallets.Add(existing);

        var handler = new CreateWalletHandler(_wallets, _unitOfWork, _ids, _clock);

        await Assert.ThrowsAsync<ConflictException>(() =>
            handler.HandleAsync(new CreateWalletCommand(userId, "NGN")));
    }

    [Fact]
    public async Task CreateWallet_throws_DomainException_for_invalid_currency()
    {
        var handler = new CreateWalletHandler(_wallets, _unitOfWork, _ids, _clock);

        await Assert.ThrowsAsync<DomainException>(() =>
            handler.HandleAsync(new CreateWalletCommand(Guid.NewGuid(), "INVALID")));
    }

    [Fact]
    public async Task GetWalletBalance_returns_balance_for_existing_wallet()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(Guid.NewGuid(), userId, Currency.NGN);
        wallet.Credit(Money.FromNaira(5000m));
        _wallets.Add(wallet);

        var handler = new GetWalletBalanceHandler(_wallets);
        var result = await handler.HandleAsync(new GetWalletBalanceQuery(userId));

        Assert.Equal(wallet.Id, result.WalletId);
        Assert.Equal(userId, result.UserId);
        Assert.Equal(5000m, result.Balance);
        Assert.Equal(500_000L, result.BalanceKobo);
        Assert.Equal("NGN", result.Currency);
    }

    [Fact]
    public async Task GetWalletBalance_throws_NotFoundException_when_no_wallet()
    {
        var handler = new GetWalletBalanceHandler(_wallets);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.HandleAsync(new GetWalletBalanceQuery(Guid.NewGuid())));
    }

    [Fact]
    public async Task GetWalletHistory_returns_paged_statement_entries()
    {
        var userId = Guid.NewGuid();
        var wallet = Wallet.Create(Guid.NewGuid(), userId, Currency.NGN);
        _wallets.Add(wallet);

        _wallets.AddEntry(new WalletStatementEntry(
            Guid.NewGuid(), Guid.NewGuid(), "Credit", 1000m, "NGN", 1000m, Now.AddMinutes(-5)));
        _wallets.AddEntry(new WalletStatementEntry(
            Guid.NewGuid(), Guid.NewGuid(), "Debit", 200m, "NGN", 800m, Now));

        var handler = new GetWalletHistoryHandler(_wallets);
        var result = await handler.HandleAsync(new GetWalletHistoryQuery(userId, Page: 1, PageSize: 10));

        Assert.Equal(2, result.TotalCount);
        Assert.Equal(1, result.TotalPages);
        Assert.Equal(2, result.Items.Count);
        // Newest entry first
        Assert.Equal("Debit", result.Items[0].Direction);
        Assert.Equal("Credit", result.Items[1].Direction);
    }

    [Fact]
    public async Task GetWalletHistory_validates_pagination_bounds()
    {
        var handler = new GetWalletHistoryHandler(_wallets);
        var userId = Guid.NewGuid();

        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            handler.HandleAsync(new GetWalletHistoryQuery(userId, Page: 0, PageSize: 10)));

        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            handler.HandleAsync(new GetWalletHistoryQuery(userId, Page: 1, PageSize: 0)));

        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            handler.HandleAsync(new GetWalletHistoryQuery(userId, Page: 1, PageSize: 101)));
    }
}
