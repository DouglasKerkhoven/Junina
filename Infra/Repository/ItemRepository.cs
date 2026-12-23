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

        public async Task<bool> Desativar(int id)
        {
            var item = await _context.Itens.FirstOrDefaultAsync(x => x.Id == id);
            if (item is null) return false;
            if (item.Ativo)
            {
                item.Ativo = false;
                await _context.SaveChangesAsync();
            }
            return true;
        }
    }
}
