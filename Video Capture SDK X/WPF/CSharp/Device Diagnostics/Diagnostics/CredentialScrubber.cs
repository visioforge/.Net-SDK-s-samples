using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Device_Diagnostics.Diagnostics
{
    /// <summary>Removes credentials and IP addresses from text before it leaves the machine.</summary>
    public class CredentialScrubber
    {
        private static readonly Regex UserInfoRegex = new Regex(
            @"([a-zA-Z][a-zA-Z0-9+.-]*://)([^/@\s""'<>]+)@",
            RegexOptions.Compiled);

        private static readonly Regex CredentialParamRegex = new Regex(
            @"([?&;#](?:user|username|login|password|pass|pwd|token|auth|key|apikey)=)([^&\s#""'<>]*)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex Ipv4Regex = new Regex(
            @"\b(?:(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)\.){3}(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)\b",
            RegexOptions.Compiled);

        private static readonly Regex Ipv6CandidateRegex = new Regex(
            @"(?<![0-9A-Fa-f:])[0-9A-Fa-f:]{2,}(?![0-9A-Fa-f:])",
            RegexOptions.Compiled);

        private readonly List<string> _secrets = new List<string>();
        private readonly List<string> _exempt = new List<string>();

        public void AddSecret(string secret)
        {
            if (!string.IsNullOrEmpty(secret) && !_secrets.Contains(secret))
            {
                _secrets.Add(secret);
            }
        }

        /// <summary>Keeps a non-address literal that has the shape of an IP (a driver version, e.g. 16.6.0.0) out of the IP replacement.</summary>
        public void AddExempt(string value)
        {
            if (!string.IsNullOrEmpty(value) && !_exempt.Contains(value))
            {
                _exempt.Add(value);
            }
        }

        public string Scrub(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }

            // 1. URI userinfo: scheme://user:pass@host and scheme://user@host -> scheme://***@host.
            text = UserInfoRegex.Replace(text, "$1***@");

            // 2. Query and fragment parameters by name.
            text = CredentialParamRegex.Replace(text, "$1***");

            // 3. Registered literal secrets, longest first so a shorter secret cannot split a longer one.
            foreach (var secret in _secrets.OrderByDescending(s => s.Length))
            {
                text = text.Replace(secret, "***", StringComparison.Ordinal);
            }

            // 4. IP literals.
            text = Ipv4Regex.Replace(text, m => _exempt.Contains(m.Value) ? m.Value : "<ip>");
            text = Ipv6CandidateRegex.Replace(text, m => IsIpv6(m.Value) && !_exempt.Contains(m.Value) ? "<ip>" : m.Value);

            return text;
        }

        private static bool IsIpv6(string candidate)
        {
            var hasHexDigit = false;
            foreach (var c in candidate)
            {
                if (c != ':')
                {
                    hasHexDigit = true;
                    break;
                }
            }

            if (!hasHexDigit || !candidate.Contains(":"))
            {
                return false;
            }

            return IPAddress.TryParse(candidate, out var address) && address.AddressFamily == AddressFamily.InterNetworkV6;
        }
    }
}
