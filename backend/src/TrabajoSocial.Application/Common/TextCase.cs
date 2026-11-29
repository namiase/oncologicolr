namespace TrabajoSocial.Application.Common;

/// <summary>
/// Mayúscula inicial en los datos que se escriben a mano. Solo se cambia la primera letra: el resto
/// queda como se escribió (no se pasa a minúsculas, para no dañar siglas ni apellidos como "McDonald").
/// Se replica en el frontend (frontend/src/lib/textCase.ts).
/// </summary>
public static class TextCase
{
    /// <summary>Partículas de los nombres que, fuera del inicio, quedan como se escribieron ("María de los Ángeles").</summary>
    private static readonly HashSet<string> Particles = new(StringComparer.OrdinalIgnoreCase) { "de", "del", "la", "las", "los", "y", "e" };

    /// <summary>
    /// Nombres y apellidos: mayúscula al inicio de cada palabra ("maría josé pérez" → "María José Pérez"),
    /// salvo las partículas que no van al inicio ("pérez de la cruz" → "Pérez de la Cruz").
    /// </summary>
    public static string? Name(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        var words = value.Split(' ');
        for (var i = 0; i < words.Length; i++)
        {
            if (words[i].Length > 0 && (i == 0 || !Particles.Contains(words[i])))
            {
                words[i] = UpperFirstLetter(words[i]);
            }
        }

        return string.Join(' ', words);
    }

    /// <summary>Textos (direcciones, lugares, observaciones…): mayúscula en la primera letra.</summary>
    public static string? Sentence(string? value) => string.IsNullOrEmpty(value) ? value : UpperFirstLetter(value);

    /// <summary>
    /// Pone en mayúscula la primera letra si va al comienzo (se saltan signos como "¿", "(" o comillas).
    /// Si el texto empieza con un número ("23 de Enero"), no se cambia.
    /// </summary>
    private static string UpperFirstLetter(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsLetter(c))
            {
                return char.IsLower(c) ? string.Concat(text.AsSpan(0, i), char.ToUpperInvariant(c).ToString(), text.AsSpan(i + 1)) : text;
            }

            if (char.IsDigit(c))
            {
                return text;
            }
        }

        return text;
    }
}
