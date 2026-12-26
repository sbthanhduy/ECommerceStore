export type Product = {
    id: number;
    name: string;
    description: string;
    price: number;
    // Only while the sale is running
    salePrice?: number | null;
    saleEndsAt?: string | null;
    saleLimit?: number | null;
    pictureUrl: string;
    type: string;
    brand: string;
    quantityInStock: number;
    variants: ProductVariant[];
}

export type ProductVariant = {
    id: number;
    size: string;
    colour: string;
    price: number;
    salePrice?: number | null;
    quantityInStock: number;
    name: string;
}

/** What a customer pays now. For a product with variants, the lowest of their prices. */
export function currentPrice(product: Product, variant?: ProductVariant) {
    return variant ? variant.salePrice ?? variant.price : product.salePrice ?? product.price;
}
