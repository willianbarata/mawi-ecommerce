using Orbe.Modules.Platform.Contracts;
using Orbe.SharedKernel.ValueObjects;

namespace Orbe.Modules.Platform.Domain.Catalog;

/// <summary>Perfil de negócio: preset aplicado no onboarding (docs/01-segmentos-perfis.md).</summary>
public sealed record BusinessProfile(
    string Code,
    string Name,
    string Description,
    string[] DefaultModules,
    IReadOnlyDictionary<string, string> Terminology,
    string? AssetType);

public sealed record Segment(string Name, string ProfileCode);

public sealed record Plan(string Code, string Name, decimal MonthlyPrice, int MaxCommercialModules, int MaxUsers, int MaxEstablishments);

public static class BusinessCatalog
{
    private static readonly Dictionary<string, string> NoTerms = [];

    public static IReadOnlyList<BusinessProfile> Profiles { get; } =
    [
        new("retail", "Varejo", "Lojas físicas e online: roupas, calçados, eletrônicos, presentes, pet shop e mais.",
            [ModuleCodes.Pos, ModuleCodes.Ecommerce, ModuleCodes.Crm], NoTerms, null),
        new("auto_parts", "Autopeças e motopeças", "Venda de peças com busca por veículo e equivalência de códigos.",
            [ModuleCodes.Pos, ModuleCodes.Ecommerce, ModuleCodes.Crm], new Dictionary<string, string> { ["asset"] = "Veículo", ["product"] = "Peça" }, "vehicle"),
        new("grocery", "Mercado e alimentos", "Supermercados, mercearias, hortifrútis, açougues, distribuidoras de bebidas.",
            [ModuleCodes.Pos, ModuleCodes.Ecommerce], NoTerms, null),
        new("food_service", "Alimentação", "Restaurantes, pizzarias, hamburguerias, lanchonetes, bares, cafés, padarias e delivery.",
            [ModuleCodes.Menu, ModuleCodes.Pos], new Dictionary<string, string> { ["product"] = "Item do cardápio", ["products"] = "Cardápio" }, null),
        new("beauty_wellness", "Beleza e bem-estar", "Barbearias, salões, estética, tatuagem, pilates, spa, banho e tosa.",
            [ModuleCodes.Scheduling, ModuleCodes.Pos, ModuleCodes.Crm], new Dictionary<string, string> { ["appointment"] = "Horário", ["appointments"] = "Agenda" }, null),
        new("health", "Saúde", "Consultórios e clínicas: psicologia, nutrição, fisioterapia, odontologia, veterinária.",
            [ModuleCodes.Scheduling, ModuleCodes.Crm], new Dictionary<string, string> { ["customer"] = "Paciente", ["customers"] = "Pacientes", ["appointment"] = "Consulta", ["appointments"] = "Consultas" }, null),
        new("repair_shop", "Oficinas e assistência técnica", "Oficinas mecânicas, assistências de celulares e computadores, lavanderias, gráficas.",
            [ModuleCodes.ServiceOrders, ModuleCodes.Pos, ModuleCodes.Crm], new Dictionary<string, string> { ["asset"] = "Equipamento", ["professional"] = "Técnico" }, "device"),
        new("field_service", "Serviços em campo", "Ar-condicionado, energia solar, segurança eletrônica, dedetização, limpeza, manutenção.",
            [ModuleCodes.ServiceOrders, ModuleCodes.Scheduling, ModuleCodes.Crm], new Dictionary<string, string> { ["asset"] = "Equipamento", ["professional"] = "Técnico" }, "equipment"),
        new("rental_booking", "Locação e reservas", "Quadras, estúdios, espaços para festas, coworking, locadoras.",
            [ModuleCodes.Scheduling, ModuleCodes.Pos], new Dictionary<string, string> { ["appointment"] = "Reserva", ["appointments"] = "Reservas" }, null),
        new("education", "Educação e turmas", "Escolas de idiomas, música, dança, futebol, cursos, autoescolas.",
            [ModuleCodes.Scheduling, ModuleCodes.Crm], new Dictionary<string, string> { ["customer"] = "Aluno", ["customers"] = "Alunos", ["professional"] = "Professor", ["appointment"] = "Aula" }, null),
        new("professional_services", "Serviços profissionais", "Escritórios, agências, imobiliárias, corretoras, lojas de veículos.",
            [ModuleCodes.Crm, ModuleCodes.Scheduling], NoTerms, null),
        new("wholesale", "Distribuição e atacado", "Distribuidoras atacadistas, de água e gás, embalagens.",
            [ModuleCodes.Pos, ModuleCodes.Crm], new Dictionary<string, string> { ["customer"] = "Cliente (PJ)" }, null),
    ];

    public static IReadOnlyList<Plan> Plans { get; } =
    [
        new("essencial", "Essencial", 99m, 1, 2, 1),
        new("profissional", "Profissional", 199m, 3, 5, 1),
        new("completo", "Completo", 399m, 6, 15, 2),
    ];

    public const string TrialPlan = "profissional";

    public static BusinessProfile? FindProfile(string code) => Profiles.FirstOrDefault(p => p.Code == code);

    public static Plan? FindPlan(string code) => Plans.FirstOrDefault(p => p.Code == code);

    /// <summary>Os ~200 segmentos atendidos e seu perfil (docs/01 §2). Usado na busca do onboarding.</summary>
    public static IReadOnlyList<Segment> Segments { get; } = BuildSegments();

    /// <summary>Busca por segmento ignorando acentos e caixa: "pizza" → Pizzarias.</summary>
    public static IReadOnlyList<Segment> SearchSegments(string? query, int limit = 20)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Segments.Take(limit).ToList();
        }

        var terms = Normalize.RemoveDiacritics(query).ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return Segments
            .Select(s => (Segment: s, Text: Normalize.RemoveDiacritics(s.Name).ToLowerInvariant()))
            .Where(x => terms.All(t => x.Text.Contains(t, StringComparison.Ordinal)))
            .OrderBy(x => x.Text.StartsWith(terms[0], StringComparison.Ordinal) ? 0 : 1)
            .ThenBy(x => x.Text.Length)
            .Take(limit)
            .Select(x => x.Segment)
            .ToList();
    }

    private static List<Segment> BuildSegments()
    {
        var map = new (string Profile, string[] Names)[]
        {
            ("retail", ["Lojas de roupas", "Lojas de calçados", "Lojas de perfumes", "Lojas de cosméticos", "Lojas de suplementos", "Lojas de eletrônicos", "Lojas de celulares", "Lojas de móveis", "Lojas de colchões", "Lojas de brinquedos", "Lojas de artigos esportivos", "Lojas de materiais de construção", "Lojas de produtos naturais", "Lojas de acessórios femininos", "Joalherias", "Óticas", "Floriculturas", "Papelarias", "Pet shops", "Lojas de produtos religiosos", "Lojas de roupas infantis", "Lojas de produtos personalizados", "Lojas de bicicletas", "Lojas de motocicletas", "Lojas de ferramentas", "Lojas de tintas", "Lojas de piscinas", "Lojas de iluminação", "Lojas de decoração", "Lojas de artesanato", "Lojas de embalagens", "Lojas de artigos para festas", "Lojas de uniformes", "Lojas de informática", "Lojas de instrumentos musicais", "Lojas de produtos agrícolas", "Lojas agropecuárias", "Casas de rações", "Lojas de doces", "Lojas de chocolates", "Empórios", "Casas de produtos artesanais"]),
            ("auto_parts", ["Lojas de autopeças", "Lojas de motopeças"]),
            ("grocery", ["Supermercados", "Mercearias", "Distribuidoras de bebidas", "Adegas", "Açougues", "Peixarias", "Hortifrutis", "Lojas de congelados"]),
            ("food_service", ["Restaurantes", "Hamburguerias", "Pizzarias", "Lanchonetes", "Pastelarias", "Sorveterias", "Açaiterias", "Cafeterias", "Padarias", "Confeitarias", "Marmitarias", "Espetarias", "Churrascarias", "Bares", "Food trucks", "Lojas de bolos", "Buffets de festas", "Restaurantes japoneses", "Rotisserias", "Casas de massas", "Empadas e salgados", "Casas de chá"]),
            ("beauty_wellness", ["Barbearias", "Salões de beleza", "Esmalterias", "Clínicas de estética", "Estúdios de tatuagem", "Estúdios de pilates", "Academias", "Personal trainers", "Massoterapeutas", "Designers de sobrancelhas", "Extensionistas de cílios", "Clínicas de depilação a laser", "Spas", "Banho e tosa"]),
            ("health", ["Clínicas odontológicas", "Clínicas médicas", "Clínicas veterinárias", "Clínicas de fisioterapia", "Consultórios de psicologia", "Consultórios de nutrição", "Clínicas de podologia", "Clínicas de fonoaudiologia", "Clínicas de oftalmologia", "Laboratórios de análises clínicas", "Centros de diagnóstico por imagem"]),
            ("repair_shop", ["Oficinas mecânicas", "Autoelétricas", "Borracharias", "Estética automotiva", "Lava-rápidos", "Assistências técnicas de celulares", "Assistências técnicas de computadores", "Assistências técnicas de eletrodomésticos", "Oficinas de motocicletas", "Chaveiros", "Costureiras", "Tapeçarias", "Lavanderias", "Gráficas", "Comunicação visual"]),
            ("field_service", ["Empresas de ar-condicionado", "Empresas de energia solar", "Empresas de segurança eletrônica", "Instalação de câmeras", "Dedetizadoras", "Limpeza de estofados", "Limpeza de piscinas", "Jardinagem", "Vidraçarias", "Serralherias", "Marcenarias", "Móveis planejados", "Provedores de internet", "Manutenção industrial", "Construtoras", "Empresas de refrigeração", "Manutenção elétrica", "Serviços hidráulicos", "Empresas de reformas", "Impermeabilização", "Empresas de pintura", "Empresas de mudanças", "Manutenção de máquinas agrícolas", "Manutenção de elevadores", "Automação residencial", "Portões eletrônicos", "Limpeza residencial", "Limpeza comercial", "Terceirização de serviços", "Segurança privada"]),
            ("rental_booking", ["Locadoras de veículos", "Locadoras de ferramentas", "Aluguel de equipamentos", "Hotéis", "Pousadas", "Pesqueiros", "Quadras esportivas", "Arenas de beach tennis", "Espaços de coworking", "Espaços para festas", "Aluguel de brinquedos", "Aluguel de roupas para festas", "Estúdios de fotografia"]),
            ("education", ["Escolas de idiomas", "Cursos profissionalizantes", "Autoescolas", "Escolas de futebol", "Escolas de dança", "Escolas de música", "Escolas particulares", "Creches particulares"]),
            ("professional_services", ["Imobiliárias", "Corretoras de seguros", "Correspondentes bancários", "Lojas de veículos", "Concessionárias", "Escritórios de contabilidade", "Escritórios de advocacia", "Agências de marketing", "Agências de viagens", "Produtoras de vídeos", "Organização de eventos", "Consultoria empresarial", "Recrutamento e seleção", "Transportadoras"]),
            ("wholesale", ["Distribuidoras atacadistas", "Distribuidoras de água e gás"]),
        };

        return map.SelectMany(m => m.Names.Select(n => new Segment(n, m.Profile)))
            .OrderBy(s => s.Name, StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), true))
            .ToList();
    }
}
