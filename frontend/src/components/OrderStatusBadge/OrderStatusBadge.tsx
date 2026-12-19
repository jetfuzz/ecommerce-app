import styles from './OrderStatusBadge.module.css';

interface OrderStatusBadgeProps {
  status: string;
}

export default function OrderStatusBadge({ status }: OrderStatusBadgeProps) {
  return (
    <span className={styles.badge} data-status={status.toLowerCase()}>
      {status}
    </span>
  );
}
