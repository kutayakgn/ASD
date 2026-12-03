using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YKBAfife.Helpers;
using YKBAfife.Services.Audit;

namespace YKBAfife.Controllers;

public sealed partial class ManagementController
{
    [AdminMutationAudit]
    [HttpPost("oyunlar/birlestir")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MergePlays([FromForm] Guid sourcePlayId, [FromForm] Guid targetPlayId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return Challenge();

        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            var source = await context.Plays.SingleOrDefaultAsync(play => play.Id == sourcePlayId && play.RecordType, cancellationToken);
            var targetExists = await context.Plays.AnyAsync(play => play.Id == targetPlayId && !play.RecordType, cancellationToken);
            if (source is null || !targetExists)
            {
                TempData["GenericPopup.Type"] = "fail";
                TempData["GenericPopup.Message"] = "Seçilen kaynak veya hedef oyun birleştirme için uygun değil. Lütfen oyunları yeniden seçin.";
                return RedirectToAction(nameof(Plays));
            }

            var now = TurkeyTime.Now;
            await context.JuryGameTicketFees
                .Where(fee => fee.PlayId == sourcePlayId && fee.IsPublished &&
                    !context.JuryGameTicketFees.Any(target => target.PlayId == targetPlayId &&
                        target.UserId == fee.UserId && target.IsPublished))
                .ExecuteUpdateAsync(update => update
                    .SetProperty(fee => fee.PlayId, targetPlayId)
                    .SetProperty(fee => fee.UpdatedAt, now)
                    .SetProperty(fee => fee.UpdatedBy, userId), cancellationToken);

            await SoftDeleteAdminPlayAsync(source, now, userId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            TempData["GenericPopup.Type"] = "success";
            TempData["GenericPopup.Message"] = "Oyunlar birleştirildi.";
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogError(exception, "Oyun birleştirme başarısız. Kaynak: {SourcePlayId}, hedef: {TargetPlayId}", sourcePlayId, targetPlayId);
            TempData["GenericPopup.Type"] = "fail";
            TempData["GenericPopup.Message"] = "Oyunlar birleştirilemedi. Lütfen tekrar deneyin.";
        }
        return RedirectToAction(nameof(Plays));
    }
}
