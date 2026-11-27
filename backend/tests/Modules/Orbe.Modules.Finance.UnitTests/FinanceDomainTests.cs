using Orbe.Modules.Finance.Domain;
using Orbe.SharedKernel.Results;
using Shouldly;
using Xunit;

namespace Orbe.Modules.Finance.UnitTests;

public sealed class FinanceDomainTests
{
    private static readonly Guid TenantId = Guid.NewGuid();

    [Fact]
    public void FinancialAccount_criacao_inicializa_saldo_e_status_ativo()
    {
        var account = new FinancialAccount(TenantId, null, "Caixa Balcão", FinancialAccountType.CashBox, 100m, true);

        account.Name.ShouldBe("Caixa Balcão");
        account.Type.ShouldBe(FinancialAccountType.CashBox);
        account.InitialBalance.ShouldBe(100m);
        account.Balance.ShouldBe(100m);
        account.IsDefault.ShouldBeTrue();
        account.Status.ShouldBe(AccountStatus.Active);
    }

    [Fact]
    public void FinancialAccount_deposito_acresce_saldo_e_gera_transacao()
    {
        var account = new FinancialAccount(TenantId, null, "Banco Principal", FinancialAccountType.BankAccount, 50m, false);

        var now = DateTimeOffset.UtcNow;
        var result = account.Deposit(150m, "Depósito de teste", now);

        result.IsSuccess.ShouldBeTrue();
        account.Balance.ShouldBe(200m);

        var tx = result.Value;
        tx.AccountId.ShouldBe(account.Id);
        tx.Kind.ShouldBe(TransactionKind.Credit);
        tx.Amount.ShouldBe(150m);
        tx.BalanceAfter.ShouldBe(200m);
        tx.Description.ShouldBe("Depósito de teste");
    }

    [Fact]
    public void FinancialAccount_saque_reduz_saldo_e_gera_transacao()
    {
        var account = new FinancialAccount(TenantId, null, "Caixa", FinancialAccountType.CashBox, 100m, false);

        var now = DateTimeOffset.UtcNow;
        var result = account.Withdraw(40m, "Pagamento avulso", now);

        result.IsSuccess.ShouldBeTrue();
        account.Balance.ShouldBe(60m);

        var tx = result.Value;
        tx.Kind.ShouldBe(TransactionKind.Debit);
        tx.Amount.ShouldBe(40m);
        tx.BalanceAfter.ShouldBe(60m);
    }

    [Fact]
    public void FinancialAccount_saque_com_saldo_insuficiente_falha_quando_negativo_nao_permitido()
    {
        var account = new FinancialAccount(TenantId, null, "Caixa", FinancialAccountType.CashBox, 30m, false);

        var result = account.Withdraw(50m, "Retirada", DateTimeOffset.UtcNow, allowNegative: false);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(FinanceErrors.InsufficientFunds.Code);
        account.Balance.ShouldBe(30m);
    }

    [Fact]
    public void FinancialAccount_valor_zero_ou_negativo_retorna_erro()
    {
        var account = new FinancialAccount(TenantId, null, "Caixa", FinancialAccountType.CashBox, 0m, false);

        var resDep = account.Deposit(-10m, "Inválido", DateTimeOffset.UtcNow);
        var resWd = account.Withdraw(0m, "Inválido", DateTimeOffset.UtcNow);

        resDep.IsFailure.ShouldBeTrue();
        resDep.Error.Code.ShouldBe(FinanceErrors.InvalidAmount.Code);
        resWd.IsFailure.ShouldBeTrue();
        resWd.Error.Code.ShouldBe(FinanceErrors.InvalidAmount.Code);
    }

    [Fact]
    public void Receivable_criacao_e_liquidacao_parcial_e_total()
    {
        var due = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(15));
        var rec = new Receivable(TenantId, null, "Venda a prazo", 100m, due, customerName: "Maria");

        rec.Status.ShouldBe(ReceivableStatus.Pending);
        rec.Amount.ShouldBe(100m);
        rec.PaidAmount.ShouldBe(0m);

        var accountId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        // Liquidação parcial
        var partRes = rec.Receive(40m, accountId, now, "1ª parcela");
        partRes.IsSuccess.ShouldBeTrue();
        rec.PaidAmount.ShouldBe(40m);
        rec.Status.ShouldBe(ReceivableStatus.PartiallyPaid);

        // Liquidação total
        var fullRes = rec.Receive(60m, accountId, now, "Quitação");
        fullRes.IsSuccess.ShouldBeTrue();
        rec.PaidAmount.ShouldBe(100m);
        rec.Status.ShouldBe(ReceivableStatus.Paid);

        // Tentar receber novamente quando já quitado
        var errRes = rec.Receive(10m, accountId, now);
        errRes.IsFailure.ShouldBeTrue();
        errRes.Error.Code.ShouldBe(FinanceErrors.ReceivableAlreadyPaid.Code);
    }

    [Fact]
    public void Receivable_cancelamento_funciona_e_impede_recebimento()
    {
        var rec = new Receivable(TenantId, null, "A cancelar", 50m, DateOnly.FromDateTime(DateTime.UtcNow));

        var cancelRes = rec.Cancel("Cliente desistiu");
        cancelRes.IsSuccess.ShouldBeTrue();
        rec.Status.ShouldBe(ReceivableStatus.Canceled);

        var receiveRes = rec.Receive(50m, Guid.NewGuid(), DateTimeOffset.UtcNow);
        receiveRes.IsFailure.ShouldBeTrue();
        receiveRes.Error.Code.ShouldBe(FinanceErrors.ReceivableAlreadyCanceled.Code);
    }

    [Fact]
    public void Payable_criacao_e_pagamento_parcial_e_total()
    {
        var due = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30));
        var payable = new Payable(TenantId, null, "Fornecedor Tecidos", 300m, due, supplierName: "Tecidos SA");

        payable.Status.ShouldBe(PayableStatus.Pending);
        payable.Amount.ShouldBe(300m);

        var accountId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        var part = payable.Pay(100m, accountId, now);
        part.IsSuccess.ShouldBeTrue();
        payable.PaidAmount.ShouldBe(100m);
        payable.Status.ShouldBe(PayableStatus.PartiallyPaid);

        var full = payable.Pay(200m, accountId, now);
        full.IsSuccess.ShouldBeTrue();
        payable.PaidAmount.ShouldBe(300m);
        payable.Status.ShouldBe(PayableStatus.Paid);

        var err = payable.Pay(50m, accountId, now);
        err.IsFailure.ShouldBeTrue();
        err.Error.Code.ShouldBe(FinanceErrors.PayableAlreadyPaid.Code);
    }

    [Fact]
    public void Payable_cancelamento_impede_pagamento()
    {
        var payable = new Payable(TenantId, null, "Conta indevida", 80m, DateOnly.FromDateTime(DateTime.UtcNow));

        var cancel = payable.Cancel("Cobrança duplicada");
        cancel.IsSuccess.ShouldBeTrue();
        payable.Status.ShouldBe(PayableStatus.Canceled);

        var pay = payable.Pay(80m, Guid.NewGuid(), DateTimeOffset.UtcNow);
        pay.IsFailure.ShouldBeTrue();
        pay.Error.Code.ShouldBe(FinanceErrors.PayableAlreadyCanceled.Code);
    }
}
