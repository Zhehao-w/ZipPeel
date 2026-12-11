using System;
using System.Collections.Generic;
using System.Linq;

namespace ZipPeel
{
    internal sealed class PasswordMemory
    {
        private readonly List<string> verified = new List<string>();

        internal Queue<string> Candidates(string preferred, string initial)
        {
            var candidates = new Queue<string>(new[] { preferred }.Concat(verified).Concat(new[] { initial })
                .Where(value => !string.IsNullOrEmpty(value)).Distinct(StringComparer.Ordinal));
            if (candidates.Count == 0)
                candidates.Enqueue(string.Empty);
            return candidates;
        }

        internal bool IsMostRecent(string password)
        {
            return verified.Count != 0 && verified[0] == password;
        }

        internal void Remember(string password)
        {
            if (IsMostRecent(password))
                return;
            verified.Remove(password);
            verified.Insert(0, password);
        }
    }
}
