using curitibano.microservico.junina.Domain.Entity;
using Microsoft.EntityFrameworkCore;
using System;

namespace curitibano.microservico.junina.Infra.Repository
{
    public class ItemRepository
    {
        private readonly JuninaDbContext _context;

        public ItemRepository(JuninaDbContext context)
        {
            _context = context;
        }

        public async Task Adicionar(Item item)
        {
             _context.Itens.Add(item);
            await _context.SaveChangesAsync();
        }

        public async Task<Item?> ObterPorId(int id)
        {
            return await _context.Itens.FirstOrDefaultAsync(x => x.Id == id && x.Ativo);
        }

        public async Task<List<Item>> ObterTodos()
        {
            return await _context.Itens.Where(x => x.Ativo).ToListAsync();
        }

        public async Task Atualizar(Item item)
        {
            _context.Itens.Update(item);
            await _context.SaveChangesAsync();
        }

        public async Task<bool> Desativar(int id) => await DesativarComResultado(id) != ItemDeactivationResult.Missing;

        public async Task<ItemDeactivationResult> DesativarComResultado(int id)
        {
            var changed = await _context.Itens.Where(x => x.Id == id && x.Ativo)
                .ExecuteUpdateAsync(update => update.SetProperty(x => x.Ativo, false));
            if (changed == 1) return ItemDeactivationResult.Deactivated;
            return await _context.Itens.AnyAsync(x => x.Id == id)
                ? ItemDeactivationResult.AlreadyInactive : ItemDeactivationResult.Missing;
        }
    }
}

namespace curitibano.microservico.junina.Infra.Repository
{
    public enum ItemDeactivationResult { Missing, AlreadyInactive, Deactivated }
}
