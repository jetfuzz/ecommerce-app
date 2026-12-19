import { formatPrice } from '../../utils/formatPrice';
import styles from './CartPage.module.css';
import { Info, Lock, Minus, Plus, Trash2 } from 'lucide-react';
import { useCartContext } from '../../context/CartContext';
import { createCheckoutSession } from '../../api/checkout';
import { useState } from 'react';
import Spinner from '../../components/Spinner/Spinner';
import { Link } from 'react-router';

export default function CartPage() {
  const { cartState, isMutating, updateQuantity, removeFromCart } =
    useCartContext();
  const [isCheckingOut, setIsCheckingOut] = useState(false);
  const [checkoutError, setCheckoutError] = useState<string | null>(null);

  async function handleCheckout() {
    setIsCheckingOut(true);
    setCheckoutError(null);
    try {
      const session = await createCheckoutSession();
      window.location.href = session.url;
    } catch (err) {
      console.error(err);
      setCheckoutError(
        'Something went wrong starting checkout. Please try again.',
      );
      setIsCheckingOut(false);
    }
  }

  if (cartState.status === 'idle') return null;
  if (cartState.status === 'loading') return <Spinner />;
  if (cartState.status === 'error') return <p>{cartState.message}</p>;

  const cart = cartState.data;

  if (cart.items.length === 0)
    return (
      <div className={styles.emptyCart}>
        <h1 className={styles.emptyHeading}>You have no items in your cart.</h1>
        <Link to="/shop" className={styles.shopButton}>
          Shop Now
        </Link>
      </div>
    );

  return (
    <div>
      <h1 className={styles.cartTitle}>My Cart ({cart.totalItemCount})</h1>
      <div className={styles.cartPage}>
        <div className={styles.cart}>
          {cart.items.map((item) => (
            <div key={item.productId} className={styles.cartItem}>
              <div className={styles.imageWrapper}>
                <img
                  src={item.productImage ?? undefined}
                  alt={item.productTitle}
                />
              </div>
              <div className={styles.itemInfo}>
                <h3>{item.productTitle}</h3>
                <p className={styles.category}>{item.productCategoryName}</p>
              </div>
              <div className={styles.cartActions}>
                <div className={styles.quantity}>
                  <button
                    onClick={() => updateQuantity(item.id, item.quantity - 1)}
                    disabled={item.quantity <= 1 || isMutating}
                    aria-label="Decrease quantity"
                  >
                    <Minus size={14} strokeWidth={1.5} aria-hidden="true" />
                  </button>
                  <span>{item.quantity}</span>
                  <button
                    onClick={() => updateQuantity(item.id, item.quantity + 1)}
                    disabled={isMutating || item.quantity >= item.productStock}
                    aria-label="Increase quantity"
                  >
                    <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
                  </button>
                </div>
                <button
                  className={styles.deleteButton}
                  onClick={() => removeFromCart(item.id)}
                  disabled={isMutating}
                  aria-label="Remove item from cart"
                >
                  <Trash2 size={18} strokeWidth={1.5} />
                </button>
                <p className={styles.price}>
                  {formatPrice(item.productPrice * item.quantity)}
                </p>
              </div>
            </div>
          ))}
        </div>

        <div className={styles.orderSummary}>
          <h2 className={styles.summaryTitle}>Order Summary</h2>
          <p className={styles.orderTotal}>
            <span>Estimated total</span>
            <span>{formatPrice(cart.subtotal)}</span>
          </p>

          {checkoutError && (
            <p className={styles.error} role="alert">
              {checkoutError}
            </p>
          )}

          <button
            className={styles.checkoutBtn}
            onClick={handleCheckout}
            disabled={isCheckingOut || isMutating}
          >
            <span>{isCheckingOut ? 'Redirecting...' : 'Checkout'}</span>
            {!isCheckingOut && (
              <Lock size={14} strokeWidth={1.5} aria-hidden="true" />
            )}
          </button>

          <div className={styles.testMode}>
            <Info
              size={16}
              strokeWidth={1.5}
              aria-hidden="true"
              className={styles.testModeIcon}
            />
            <p>
              <span className={styles.testModeLabel}>Test mode</span>
              This is a demo store, no real charges occur. Use card{' '}
              <span className={styles.testCard}>4242 4242 4242 4242</span> with
              any future expiry and any CVC.
            </p>
          </div>
        </div>
      </div>
    </div>
  );
}
