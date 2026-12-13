using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Restaurant.Application.Interfaces;
using Restaurant.Domain.Entities;
using Restaurant.Infrastructure.Data;
using Restaurant.Infrastructure.Identity;

namespace Restaurant.Infrastructure.Services;

public class EmployeService : IEmployeService
{
    private readonly RestaurantDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;

    public EmployeService(RestaurantDbContext db, UserManager<ApplicationUser> userManager, RoleManager<IdentityRole> roleManager)
    {
        _db = db;
        _userManager = userManager;
        _roleManager = roleManager;
    }

    public async Task<Employe> CreerEmployeAsync(Employe employe, bool creerCompte, string? motDePasseInitial, string adminUserId, CancellationToken ct = default)
    {
        await EnsureAdminActorAsync(adminUserId);
        await ValidateEmployeAsync(employe, null, ct);

        var email = employe.Email.Trim().ToLowerInvariant();
        employe.Email = email;
        employe.Nom = employe.Nom.Trim();
        employe.Prenom = employe.Prenom.Trim();
        employe.Poste = employe.Poste.Trim();
        employe.Telephone = string.IsNullOrWhiteSpace(employe.Telephone) ? null : employe.Telephone.Trim();

        if (await _db.Employes.AnyAsync(e => e.Email.ToLower() == email, ct))
            throw new InvalidOperationException("Un employé avec cet email existe déjà.");
        if (await _db.Clients.AnyAsync(c => c.Email.ToLower() == email, ct))
            throw new InvalidOperationException("Cet email est déjà utilisé par un client.");

        var existingUser = await _userManager.FindByEmailAsync(email);
        if (creerCompte)
        {
            if (existingUser != null)
                throw new InvalidOperationException("Un compte utilisateur existe déjà avec cet email.");
            if (string.IsNullOrWhiteSpace(motDePasseInitial))
                throw new InvalidOperationException("Le mot de passe initial est obligatoire pour créer un compte.");

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                Nom = employe.Nom,
                Prenom = employe.Prenom,
                EstActif = employe.EstActif,
                MustChangePassword = true
            };
            var create = await _userManager.CreateAsync(user, motDePasseInitial);
            if (!create.Succeeded)
                throw new InvalidOperationException("Création du compte impossible : " + string.Join(" ", create.Errors.Select(e => e.Description)));

            await EnsureRoleExistsAsync("Employe");
            var roleResult = await _userManager.AddToRoleAsync(user, "Employe");
            if (!roleResult.Succeeded)
                throw new InvalidOperationException("Attribution du rôle Employé impossible : " + string.Join(" ", roleResult.Errors.Select(e => e.Description)));

            employe.IdentityUserId = user.Id;
        }
        else
        {
            // Pas de création de compte. Pas d'association silencieuse d'un compte existant.
            employe.IdentityUserId = null;
        }

        _db.Employes.Add(employe);
        await _db.SaveChangesAsync(ct);
        return employe;
    }

    public async Task<Employe> ModifierEmployeAsync(Employe employe, string adminUserId, CancellationToken ct = default)
    {
        await EnsureAdminActorAsync(adminUserId);
        var entity = await _db.Employes.FirstOrDefaultAsync(e => e.Id == employe.Id, ct)
            ?? throw new InvalidOperationException("Employé introuvable.");

        await ValidateEmployeAsync(employe, entity.Id, ct);
        var email = employe.Email.Trim().ToLowerInvariant();

        if (await _db.Employes.AnyAsync(e => e.Id != entity.Id && e.Email.ToLower() == email, ct))
            throw new InvalidOperationException("Un autre employé utilise déjà cet email.");
        if (await _db.Clients.AnyAsync(c => c.Email.ToLower() == email, ct))
            throw new InvalidOperationException("Cet email est déjà utilisé par un client.");

        // If linked to identity, keep identity in sync (email/name/active) safely
        if (!string.IsNullOrWhiteSpace(entity.IdentityUserId))
        {
            var user = await _userManager.FindByIdAsync(entity.IdentityUserId);
            if (user != null)
            {
                // prevent taking over another identity email
                var other = await _userManager.FindByEmailAsync(email);
                if (other != null && other.Id != user.Id)
                    throw new InvalidOperationException("Un autre compte utilisateur utilise déjà cet email.");

                user.Email = email;
                user.UserName = email;
                user.Nom = employe.Nom.Trim();
                user.Prenom = employe.Prenom.Trim();
                user.EstActif = entity.EstActif; // status change goes through SetActifAsync
                var upd = await _userManager.UpdateAsync(user);
                if (!upd.Succeeded)
                    throw new InvalidOperationException("Mise à jour du compte utilisateur impossible : " + string.Join(" ", upd.Errors.Select(e => e.Description)));
            }
        }
        else
        {
            // no linked identity - changing email must not conflict with an existing identity account
            var existingUser = await _userManager.FindByEmailAsync(email);
            if (existingUser != null)
                throw new InvalidOperationException("Un compte utilisateur existe déjà avec cet email. Utilisez l'association de compte existant.");
        }

        entity.Nom = employe.Nom.Trim();
        entity.Prenom = employe.Prenom.Trim();
        entity.Email = email;
        entity.Telephone = string.IsNullOrWhiteSpace(employe.Telephone) ? null : employe.Telephone.Trim();
        entity.Poste = employe.Poste.Trim();
        entity.DateEmbauche = employe.DateEmbauche;

        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task<Employe> SetActifAsync(int employeId, bool actif, string adminUserId, CancellationToken ct = default)
    {
        await EnsureAdminActorAsync(adminUserId);
        var entity = await _db.Employes.FirstOrDefaultAsync(e => e.Id == employeId, ct)
            ?? throw new InvalidOperationException("Employé introuvable.");

        if (!string.IsNullOrWhiteSpace(entity.IdentityUserId))
        {
            var user = await _userManager.FindByIdAsync(entity.IdentityUserId);
            if (user != null)
            {
                var roles = await _userManager.GetRolesAsync(user);
                if (!actif)
                {
                    if (roles.Contains("Admin"))
                        throw new InvalidOperationException("Impossible de désactiver un compte administrateur.");
                    if (user.Id == adminUserId)
                        throw new InvalidOperationException("Vous ne pouvez pas désactiver votre propre compte.");
                }

                user.EstActif = actif;
                // also update lockout to be safe (blocks Identity sign-in)
                if (!actif)
                {
                    user.LockoutEnabled = true;
                    user.LockoutEnd = DateTimeOffset.MaxValue;
                }
                else
                {
                    user.LockoutEnd = null;
                }

                var upd = await _userManager.UpdateAsync(user);
                if (!upd.Succeeded)
                    throw new InvalidOperationException("Mise à jour du compte utilisateur impossible : " + string.Join(" ", upd.Errors.Select(e => e.Description)));
            }
        }
        else
        {
            // no identity account; still allow toggling employee record
            if (!actif && entity.Email.Equals((await GetActorEmailAsync(adminUserId)) ?? "", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Vous ne pouvez pas désactiver votre propre compte.");
        }

        entity.EstActif = actif;
        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task<Employe> AssocierCompteExistantAsync(int employeId, string emailCompte, string adminUserId, CancellationToken ct = default)
    {
        await EnsureAdminActorAsync(adminUserId);
        var entity = await _db.Employes.FirstOrDefaultAsync(e => e.Id == employeId, ct)
            ?? throw new InvalidOperationException("Employé introuvable.");
        if (!string.IsNullOrWhiteSpace(entity.IdentityUserId))
            throw new InvalidOperationException("Cet employé est déjà associé à un compte utilisateur.");

        var email = (emailCompte ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email)) throw new InvalidOperationException("L'email du compte à associer est obligatoire.");

        var user = await _userManager.FindByEmailAsync(email)
            ?? throw new InvalidOperationException("Aucun compte utilisateur trouvé avec cet email.");

        // do not allow linking an account already linked to another employee
        var linkedToOther = await _db.Employes.AnyAsync(e => e.Id != entity.Id && e.IdentityUserId == user.Id, ct);
        if (linkedToOther)
            throw new InvalidOperationException("Ce compte utilisateur est déjà associé à un autre employé.");

        // security: do not allow associating/link-managing an admin account through employee module
        var roles = await _userManager.GetRolesAsync(user);
        if (roles.Contains("Admin"))
            throw new InvalidOperationException("L'association d'un compte administrateur n'est pas autorisée depuis ce module.");
        if (roles.Contains("Client"))
            throw new InvalidOperationException("Ce compte est un compte client et ne peut pas être associé à un employé.");

        await EnsureRoleExistsAsync("Employe");
        if (!roles.Contains("Employe"))
        {
            var addRole = await _userManager.AddToRoleAsync(user, "Employe");
            if (!addRole.Succeeded)
                throw new InvalidOperationException("Attribution du rôle Employé impossible : " + string.Join(" ", addRole.Errors.Select(e => e.Description)));
        }

        // keep coherence
        user.Nom = entity.Nom;
        user.Prenom = entity.Prenom;
        user.Email = entity.Email.Trim().ToLowerInvariant();
        user.UserName = user.Email;
        user.EstActif = entity.EstActif;
        user.LockoutEnd = entity.EstActif ? null : DateTimeOffset.MaxValue;
        user.LockoutEnabled = !entity.EstActif ? true : user.LockoutEnabled;
        var upd = await _userManager.UpdateAsync(user);
        if (!upd.Succeeded)
            throw new InvalidOperationException("Mise à jour du compte utilisateur impossible : " + string.Join(" ", upd.Errors.Select(e => e.Description)));

        // also ensure no other identity conflicts with employee email (handled by update check), and align entity email
        entity.IdentityUserId = user.Id;
        entity.Email = user.Email;
        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task ReinitialiserMotDePasseAsync(int employeId, string nouveauMotDePasse, string adminUserId, CancellationToken ct = default)
    {
        await EnsureAdminActorAsync(adminUserId);
        var entity = await _db.Employes.FirstOrDefaultAsync(e => e.Id == employeId, ct)
            ?? throw new InvalidOperationException("Employé introuvable.");
        if (string.IsNullOrWhiteSpace(entity.IdentityUserId))
            throw new InvalidOperationException("Cet employé n'a pas de compte utilisateur associé.");
        var user = await _userManager.FindByIdAsync(entity.IdentityUserId)
            ?? throw new InvalidOperationException("Compte utilisateur associé introuvable.");

        var roles = await _userManager.GetRolesAsync(user);
        if (roles.Contains("Admin"))
            throw new InvalidOperationException("La réinitialisation du mot de passe d'un administrateur n'est pas autorisée depuis ce module.");
        if (string.IsNullOrWhiteSpace(nouveauMotDePasse))
            throw new InvalidOperationException("Le nouveau mot de passe est obligatoire.");

        // NB : GeneratePasswordResetTokenAsync/ResetPasswordAsync exigent un fournisseur de jetons
        // (« Default ») enregistré via AddDefaultTokenProviders(), qui n'existe que dans le framework
        // ASP.NET Core partagé — indisponible dans le BackOffice WPF et les tests (vérifié par test).
        // On valide donc la politique de mot de passe, puis on hache directement (équivalent fonctionnel).
        var validator = new PasswordValidator<ApplicationUser>();
        var validation = await validator.ValidateAsync(_userManager, user, nouveauMotDePasse);
        if (!validation.Succeeded)
            throw new InvalidOperationException("Réinitialisation impossible : " + string.Join(" ", validation.Errors.Select(e => e.Description)));

        user.PasswordHash = _userManager.PasswordHasher.HashPassword(user, nouveauMotDePasse);
        // L'employé devra définir son propre mot de passe au premier accès web.
        user.MustChangePassword = true;
        var maj = await _userManager.UpdateAsync(user);
        if (!maj.Succeeded)
            throw new InvalidOperationException("Réinitialisation impossible : " + string.Join(" ", maj.Errors.Select(e => e.Description)));
    }

    public async Task<EmployeCompteInfo?> GetCompteInfoAsync(int employeId, CancellationToken ct = default)
    {
        var entity = await _db.Employes.AsNoTracking().FirstOrDefaultAsync(e => e.Id == employeId, ct);
        if (entity == null) return null;
        if (string.IsNullOrWhiteSpace(entity.IdentityUserId))
        {
            return new EmployeCompteInfo { EmployeId = entity.Id, CompteExiste = false, CompteActif = false, Email = entity.Email };
        }
        var user = await _userManager.FindByIdAsync(entity.IdentityUserId);
        if (user == null)
            return new EmployeCompteInfo { EmployeId = entity.Id, IdentityUserId = entity.IdentityUserId, CompteExiste = false, CompteActif = false, Email = entity.Email };
        var roles = await _userManager.GetRolesAsync(user);
        return new EmployeCompteInfo
        {
            EmployeId = entity.Id,
            IdentityUserId = user.Id,
            Email = user.Email,
            UserName = user.UserName,
            CompteExiste = true,
            CompteActif = user.EstActif,
            Roles = roles.ToList()
        };
    }

    private async Task EnsureAdminActorAsync(string adminUserId)
    {
        if (string.IsNullOrWhiteSpace(adminUserId))
            throw new InvalidOperationException("Action non autorisée.");
        var actor = await _userManager.FindByIdAsync(adminUserId)
            ?? throw new InvalidOperationException("Utilisateur courant introuvable.");
        if (!actor.EstActif)
            throw new InvalidOperationException("Compte utilisateur désactivé.");
        var roles = await _userManager.GetRolesAsync(actor);
        if (!roles.Contains("Admin"))
            throw new InvalidOperationException("Seul un administrateur peut gérer les employés et leurs comptes.");
    }

    private async Task<string?> GetActorEmailAsync(string adminUserId)
    {
        var actor = await _userManager.FindByIdAsync(adminUserId);
        return actor?.Email;
    }

    private static async Task ValidateEmployeAsync(Employe e, int? existingId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(e.Nom)) throw new InvalidOperationException("Le nom est obligatoire.");
        if (string.IsNullOrWhiteSpace(e.Prenom)) throw new InvalidOperationException("Le prénom est obligatoire.");
        if (string.IsNullOrWhiteSpace(e.Email)) throw new InvalidOperationException("L'email est obligatoire.");
        if (string.IsNullOrWhiteSpace(e.Poste)) throw new InvalidOperationException("Le poste est obligatoire.");
        if (e.Nom.Trim().Length > 100 || e.Prenom.Trim().Length > 100 || e.Poste.Trim().Length > 100) throw new InvalidOperationException("Un champ dépasse la longueur maximale autorisée.");
        if (e.Email.Trim().Length > 200) throw new InvalidOperationException("L'email est trop long.");
        if (!IsValidEmail(e.Email.Trim())) throw new InvalidOperationException("Le format de l'email est invalide.");
        if (!string.IsNullOrWhiteSpace(e.Telephone) && (e.Telephone.Trim().Length > 30 || !IsValidPhone(e.Telephone.Trim())))
            throw new InvalidOperationException("Le format du téléphone est invalide.");
        if (e.DateEmbauche == default) throw new InvalidOperationException("La date d'embauche est obligatoire.");
        await Task.CompletedTask;
    }

    private async Task EnsureRoleExistsAsync(string role)
    {
        if (!await _roleManager.RoleExistsAsync(role))
        {
            var r = await _roleManager.CreateAsync(new IdentityRole(role));
            if (!r.Succeeded)
                throw new InvalidOperationException("Impossible de créer le rôle Employé.");
        }
    }

    private static bool IsValidEmail(string email)
    {
        try { var a = new System.Net.Mail.MailAddress(email); return string.Equals(a.Address, email, StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }
    private static bool IsValidPhone(string phone) => System.Text.RegularExpressions.Regex.IsMatch(phone, @"^[0-9+().\-\s]{6,30}$");
}




