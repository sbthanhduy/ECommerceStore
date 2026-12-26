export interface Order {
    id: number
    orderDate: string
    buyerEmail: string
    shippingAddress: ShippingAddress
    deliveryMethod: string
    shippingPrice: number
    paymentSummary?: PaymentSummary
    orderItems: OrderItem[]
    subtotal: number
    discount?: number
    taxName?: string
    taxPercent: number
    taxAmount: number
    taxIncluded: boolean
    status: string
    total: number
    refundedAmount: number
    carrier?: string
    trackingNumber?: string
    shippedAt?: string
    deliveredAt?: string
    paymentIntentId: string
  }
  
  export interface ShippingAddress {
    name: string
    line1: string
    line2?: string
    city: string
    state: string
    postalCode: string
    country: string
  }
  
  export interface PaymentSummary {
    last4: string
    brand: string
    expMonth: number
    expYear: number
  }
  
  export interface OrderItem {
    productId: number
    variantId?: number
    variantName?: string
    productName: string
    pictureUrl: string
    price: number
    quantity: number
  }
  
  export interface OrderToCreate {
    cartId: string;
    deliveryMethodId: number;
    shippingAddress: ShippingAddress;
    paymentSummary: PaymentSummary;
  }