using Bogus;

namespace Orbe.Testing;

/// <summary>Dados falsos brasileiros válidos para testes (F0-QA-05).</summary>
public static class BrazilianFaker
{
    private static readonly Faker Faker = new("pt_BR");
    private static readonly object Sync = new();

    private static readonly int[] Ddds =
    [
        11, 12, 13, 14, 15, 16, 17, 18, 19, 21, 22, 24, 27, 28, 31, 32, 33, 34, 35, 37, 38, 41, 42, 43, 44, 45, 46,
        47, 48, 49, 51, 53, 54, 55, 61, 62, 63, 64, 65, 66, 67, 68, 69, 71, 73, 74, 75, 77, 79, 81, 82, 83, 84, 85,
        86, 87, 88, 89, 91, 92, 93, 94, 95, 96, 97, 98, 99,
    ];

    public static Faker Instance => Faker;

    /// <summary>CPF válido, só dígitos.</summary>
    public static string Cpf()
    {
        int[] digits;
        lock (Sync)
        {
            digits = Enumerable.Range(0, 9).Select(_ => Faker.Random.Int(0, 9)).ToArray();
        }

        if (digits.All(d => d == digits[0]))
        {
            digits[8] = (digits[8] + 1) % 10;
        }

        var all = digits.ToList();
        all.Add(CheckDigit(all, 10));
        all.Add(CheckDigit(all, 11));
        return string.Concat(all);

        static int CheckDigit(List<int> values, int startWeight)
        {
            var sum = values.Select((v, i) => v * (startWeight - i)).Sum();
            var rest = sum % 11;
            return rest < 2 ? 0 : 11 - rest;
        }
    }

    /// <summary>CNPJ numérico válido, só dígitos (matriz 0001).</summary>
    public static string Cnpj()
    {
        List<int> digits;
        lock (Sync)
        {
            digits = Enumerable.Range(0, 8).Select(_ => Faker.Random.Int(0, 9)).ToList();
        }

        digits.AddRange([0, 0, 0, 1]);
        digits.Add(CheckDigit(digits, [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]));
        digits.Add(CheckDigit(digits, [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]));
        return string.Concat(digits);

        static int CheckDigit(List<int> values, int[] weights)
        {
            var sum = weights.Select((w, i) => w * values[i]).Sum();
            var rest = sum % 11;
            return rest < 2 ? 0 : 11 - rest;
        }
    }

    /// <summary>Celular brasileiro no formato (DD) 9XXXX-XXXX.</summary>
    public static string Mobile()
    {
        lock (Sync)
        {
            return $"({Faker.PickRandom(Ddds)}) 9{Faker.Random.Int(1000, 9999)}-{Faker.Random.Int(1000, 9999)}";
        }
    }

    public static string PersonName()
    {
        lock (Sync)
        {
            return Faker.Name.FullName();
        }
    }
}
