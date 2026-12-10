using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OdontoPrime.Api.Dtos.Convenio;
using OdontoPrime.Data;
using Microsoft.AspNetCore.Authorization;
using OdontoPrime.Autenticacao;

namespace OdontoPrime.Api.Controllers;

[Authorize(Roles = Perfis.Funcionario)]
[ApiController]
[Route("[controller]")]
public class ConvenioController : ControllerBase
{
    private readonly AppDbContext _context;

    public ConvenioController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<IActionResult> Listar()
    {
        var convenios = await _context.Convenios
            .AsNoTracking()
            .OrderBy(c => c.Nome)
            .Select(c => new ConvenioResponseDTO { Id = c.Id, Nome = c.Nome })
            .ToListAsync();

        return Ok(convenios);
    }
}
