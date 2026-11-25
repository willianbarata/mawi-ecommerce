using Orbe.Modules.Organization.Domain;

namespace Orbe.Modules.Organization.UnitTests;

public sealed class EstablishmentTests
{
    // 2026-11-27 é sexta-feira. São Paulo = UTC-3 (sem horário de verão).
    private static DateTimeOffset SaoPaulo(int day, int hour, int minute = 0) => new(2026, 11, day, hour, minute, 0, TimeSpan.FromHours(-3));

    private static Establishment WithHours(params OpeningRange[] ranges)
    {
        var e = Establishment.Create(Guid.CreateVersion7(), "Loja").Value;
        e.SetOpeningHours(ranges, []).IsSuccess.ShouldBeTrue();
        return e;
    }

    [Fact]
    public void Horario_padrao_seg_a_sab_8_as_18()
    {
        var e = Establishment.Create(Guid.CreateVersion7(), "Loja").Value;
        e.IsOpenAt(SaoPaulo(27, 9)).ShouldBeTrue();
        e.IsOpenAt(SaoPaulo(27, 18)).ShouldBeFalse();
        e.IsOpenAt(SaoPaulo(29, 10)).ShouldBeFalse(); // domingo
    }

    [Fact]
    public void Converte_o_instante_para_o_fuso_da_unidade()
    {
        var e = WithHours(new OpeningRange(DayOfWeek.Friday, new TimeOnly(8, 0), new TimeOnly(18, 0)));
        // 11:30 UTC = 08:30 em São Paulo.
        e.IsOpenAt(new DateTimeOffset(2026, 11, 27, 11, 30, 0, TimeSpan.Zero)).ShouldBeTrue();
        e.IsOpenAt(new DateTimeOffset(2026, 11, 27, 10, 30, 0, TimeSpan.Zero)).ShouldBeFalse();
    }

    [Fact]
    public void Faixa_que_atravessa_a_meia_noite()
    {
        // Bar: sexta 18:00 até 02:00 de sábado.
        var e = WithHours(new OpeningRange(DayOfWeek.Friday, new TimeOnly(18, 0), new TimeOnly(2, 0)));
        e.IsOpenAt(SaoPaulo(27, 23)).ShouldBeTrue();
        e.IsOpenAt(SaoPaulo(28, 1, 30)).ShouldBeTrue();
        e.IsOpenAt(SaoPaulo(28, 2, 30)).ShouldBeFalse();
        e.IsOpenAt(SaoPaulo(27, 17)).ShouldBeFalse();
    }

    [Fact]
    public void Feriado_fecha_e_horario_especial_sobrepoe()
    {
        var e = Establishment.Create(Guid.CreateVersion7(), "Loja").Value;
        e.SetOpeningHours(e.OpeningHours, [
            new CalendarException(new DateOnly(2026, 11, 27), true, null, null, "Feriado municipal"),
            new CalendarException(new DateOnly(2026, 11, 28), false, new TimeOnly(10, 0), new TimeOnly(14, 0), "Horário reduzido"),
        ]);
        e.IsOpenAt(SaoPaulo(27, 10)).ShouldBeFalse();
        e.IsOpenAt(SaoPaulo(28, 9)).ShouldBeFalse();
        e.IsOpenAt(SaoPaulo(28, 11)).ShouldBeTrue();
    }

    [Fact]
    public void RN_ORG_02_pausa_sobrepoe_o_horario()
    {
        var e = Establishment.Create(Guid.CreateVersion7(), "Loja").Value;
        e.Pause();
        e.IsOpenAt(SaoPaulo(27, 10)).ShouldBeFalse();
        e.Resume();
        e.IsOpenAt(SaoPaulo(27, 10)).ShouldBeTrue();
    }

    [Fact]
    public void Aparencia_valida_cor_fonte_e_raio()
    {
        var s = OrganizationSettings.CreateDefault(Guid.CreateVersion7());
        s.UpdateAppearance(null, "#D32F2F", "#00897B", "Poppins", 16).IsSuccess.ShouldBeTrue();
        s.PrimaryColor.ShouldBe("#d32f2f");
        s.UpdateAppearance(null, "red", "#00897B", "Poppins", 16).IsFailure.ShouldBeTrue();
        s.UpdateAppearance(null, "#000000", "#000000", "Comic Sans", 16).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Presets_de_ativo_por_perfil()
    {
        AssetTypePresets.ForProfile("repair_shop").ShouldContain("device");
        AssetTypePresets.All["vehicle"].Fields.ShouldContain(f => f.Key == "plate" && f.Required);
        AssetTypePresets.All["device"].Fields.Single(f => f.Key == "unlock").Sensitive.ShouldBeTrue();
    }
}
