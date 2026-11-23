namespace ArggonStores.Application.Email;




public static class EmailAddressMasking
{




    public static string Mask(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return "***";

        var at = email.IndexOf('@');
        if (at <= 0 || at >= email.Length - 1)
            return "***";

        var local = email[..at];
        var domain = email[(at + 1)..];
        var localMask = local[0] + "***";

        var dot = domain.IndexOf('.');
        if (dot <= 0)
            return $"{localMask}@***";

        var domainMask = domain[0] + "***" + domain[dot..];
        return $"{localMask}@{domainMask}";
    }
}
