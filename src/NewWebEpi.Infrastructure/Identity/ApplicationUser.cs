using Microsoft.AspNetCore.Identity;
using NewWebEpi.Domain;

namespace NewWebEpi.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public Guid? EmpresaId { get; set; }
    public TipoEscopoUsuario TipoEscopo { get; set; } = TipoEscopoUsuario.Empresa;
    public string NomeExibicao { get; set; } = "";
    public Guid? FuncionarioId { get; set; }
    public Guid? NivelAcessoId { get; set; }
    public bool Requer2FA { get; set; }
    public bool DeveTrocarSenha { get; set; }
    public bool Ativo { get; set; } = true;
    public DateTimeOffset CriadoEmUtc { get; set; } = DateTimeOffset.UtcNow;

    public bool IsAdminRC => TipoEscopo == TipoEscopoUsuario.AdminRC;
}
