using SimpleMarketplace.Models;

namespace SimpleMarketplace.Services
{
    public class CartService
    {
        private readonly List<CartItem> _items = new();

        public List<CartItem> GetItems()
        {
            return _items.ToList();
        }

        public event Action? OnCartChanged;

        public void AddToCart(Product product)
        {
            var existingItem = _items
                .FirstOrDefault(i => i.ProductId == product.Id);

            if (existingItem != null)
            {
                existingItem.Quantity++;
            }
            else
            {
                var newItem = new CartItem
                {
                    ProductId = product.Id,
                    ProductName = product.Name,
                    UnitPrice = product.Price,
                    Quantity = 1
                };
                _items.Add(newItem);
            }
            OnCartChanged?.Invoke();
        }

        public void IncreaseQuantity(int productId)
        {
            var item = _items.FirstOrDefault(i => i.ProductId == productId);

            if (item == null)
            {
                return;
            }

            item.Quantity++;
            OnCartChanged?.Invoke();
        }

        public void DecreaseQuantity(int productId)
        {
            var item = _items.FirstOrDefault(i => i.ProductId == productId);

            if (item == null)
            {
                return;
            }
            item.Quantity--;

            if (item.Quantity <= 0)
            {
                _items.Remove(item);
            }

            OnCartChanged?.Invoke();
        }

        public void RemoveFromCart(int productId)
        {
            var item = _items.FirstOrDefault(i => i.ProductId == productId);

            if (item != null)
            {
                _items.Remove(item);
            }

            OnCartChanged?.Invoke();
        }

        public decimal GetTotal()
        {
            return _items.Sum(i => i.UnitPrice * i.Quantity);
        }

        public void ClearCart()
        {
            _items.Clear();

            OnCartChanged?.Invoke();
        }
    }
}
