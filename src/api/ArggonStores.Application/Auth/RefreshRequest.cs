using System.ComponentModel.DataAnnotations;

namespace ArggonStores.Application.Auth;

public class RefreshRequest
{
    [Required]
    [RegularExpression(@".*\S.*")]
    public string RefreshToken { get; set; } = string.Empty;
}
