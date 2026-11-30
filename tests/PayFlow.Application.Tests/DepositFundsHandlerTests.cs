using PayFlow.Application.Common;
using PayFlow.Application.Tests.Fakes;
using PayFlow.Application.Transfers;
using PayFlow.Domain.Common;
using PayFlow.Domain.Entities;
using PayFlow.Domain.Enums;
using PayFlow.Domain.ValueObjects;
using Xunit;

namespace PayFlow.Application.Tests;

public class DepositFundsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 14, 0, 0, TimeSpan.Zero);
    private readonly Guid _adminUserId = Guid.NewGuid();
    private readonly Guid _user1Id = Guid.NewGuid();
    private readonly InMemoryWalletRepository _wallets = new();
    private readonly InMemoryTransferRepository _transfers = new();
    private readonly InMemoryIdempotencyRepository _idempotency = new();
    private readonly TrackingUnitOfWork _unitOfWork = new();
    private readonly TestIdGenerator _ids = new();
    private readonly FixedTimeProvider _clock = new(Now);
    private readonly Wallet _userWallet;
    private readonly DepositFundsHandler _handler;

    public DepositFundsHandlerTests()
    {
        _userWallet = Wallet.Create(Guid.NewGuid(), _user1Id, Currency.NGN);
        _wallets.Add(_userWallet);

        _handler = new DepositFundsHandler(
            _wallets,
            _transfers,
            _idempotency,
            _unitOfWork,
            _ids,
            _clock);
    }

    [Fact]
    public async Task Deposit_credits_destination_and_debits_system_wallet()
    {
        var command = new DepositFundsCommand(
            _adminUserId,
            _userWallet.Id,
            15000m,
            "NGN",
            "deposit-key-1");

        var result = await _handler.HandleAsync(command);

        Assert.Equal(15000m, result.Amount);
        Assert.Equal("NGN", result.Currency);
        Assert.Equal(15000m, result.RecipientBalanceAfter);
        Assert.False(result.Replayed);

        // User wallet balance is updated
        Assert.Equal(15000m, _userWallet.Balance.ToNaira());

        // Transfer record is created with Deposit type
        var savedTransfer = _transfers.Saved.Single(t => t.Id == result.TransferId);
        Assert.Equal(TransferType.Deposit, savedTransfer.Type);
        Assert.Equal(Money.FromNaira(15000m), savedTransfer.Amount);

        // Double-entry entries exist: 1 debit (system), 1 credit (user)
        var debit = savedTransfer.Entries.Single(e => e.Type == LedgerEntryType.Debit);
        var credit = savedTransfer.Entries.Single(e => e.Type == LedgerEntryType.Credit);
        Assert.Equal(_userWallet.Id, credit.WalletId);
        Assert.True(debit.WalletId != _userWallet.Id);
    }

    [Fact]
    public async Task Deposit_with_same_key_is_idempotent()
    {
        var command = new DepositFundsCommand(
            _adminUserId,
            _userWallet.Id,
            5000m,
            "NGN",
            "idempotent-key-1");

        var first = await _handler.HandleAsync(command);
        var second = await _handler.HandleAsync(command);

        Assert.Equal(first.TransferId, second.TransferId);
        Assert.False(first.Replayed);
        Assert.True(second.Replayed);

        // Money was moved only once
        Assert.Equal(5000m, _userWallet.Balance.ToNaira());
        Assert.Single(_transfers.Saved);
    }

    [Fact]
    public async Task Deposit_with_same_key_but_different_amount_throws_conflict()
    {
        var command1 = new DepositFundsCommand(_adminUserId, _userWallet.Id, 5000m, "NGN", "shared-key");
        var command2 = new DepositFundsCommand(_adminUserId, _userWallet.Id, 10000m, "NGN", "shared-key");

        await _handler.HandleAsync(command1);

        await Assert.ThrowsAsync<IdempotencyKeyConflictException>(() =>
            _handler.HandleAsync(command2));
    }

    [Fact]
    public async Task Deposit_throws_NotFoundException_when_destination_wallet_missing()
    {
        var command = new DepositFundsCommand(
            _adminUserId,
            Guid.NewGuid(),
            2000m,
            "NGN",
            "missing-wallet-key");

        await Assert.ThrowsAsync<NotFoundException>(() =>
            _handler.HandleAsync(command));
    }

    [Fact]
    public async Task Deposit_rejects_missing_key_or_unsupported_currency()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            _handler.HandleAsync(new DepositFundsCommand(_adminUserId, _userWallet.Id, 1000m, "NGN", "")));

        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            _handler.HandleAsync(new DepositFundsCommand(_adminUserId, _userWallet.Id, 1000m, "USD", "key")));
    }
}
