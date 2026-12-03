using System.Linq;

namespace Cad.Geometry.Drafting
{
    public static class RevisionCodes
    {
        private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ";

        /// <summary>Ký hiệu sửa đổi kế tiếp: A → B … Z → AA; bỏ I và O (dễ nhầm với 1 và 0). Ký hiệu số: 1 → 2.</summary>
        public static string Next(string? lastRevision)
        {
            if (string.IsNullOrWhiteSpace(lastRevision)) return "A";
            string trimmed = lastRevision!.Trim().ToUpperInvariant();
            if (int.TryParse(trimmed, out int numeric)) return (numeric + 1).ToString();
            var characters = trimmed.ToCharArray();
            if (characters.Any(character => Alphabet.IndexOf(character) < 0)) return trimmed + "1";
            for (int index = characters.Length - 1; index >= 0; index--)
            {
                int position = Alphabet.IndexOf(characters[index]);
                if (position < Alphabet.Length - 1)
                {
                    characters[index] = Alphabet[position + 1];
                    return new string(characters);
                }
                characters[index] = Alphabet[0];
            }
            return Alphabet[0] + new string(characters);
        }
    }
}
