using MedLink.LIS.Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace MedLink.LIS.Api.Data;

// Пакет 3.6 «МІС-розширення»: набори даних РМК (поштові картки) і зіставлення лікарів/організацій ЄСОЗ.
// Індекси задано атрибутами [Index] на сутностях, щоб не змінювати OnModelCreating.
public partial class LisDbContext
{
    public DbSet<LabMailCard> MailCards => Set<LabMailCard>();
    public DbSet<LabMailAttachment> MailAttachments => Set<LabMailAttachment>();
    public DbSet<LabMailReply> MailReplies => Set<LabMailReply>();
    public DbSet<LabEhealthPartyMap> PartyMaps => Set<LabEhealthPartyMap>();
}
