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
    hasVideo: boolean;
    type: string;
    brand: string;
    quantityInStock: number;
    variants: ProductVariant[];
}

/** All products of one type. */
export type Category = {
    name: string;
    count: number;
    pictureUrl: string;
}

/** A product with everything its own page shows. Lists only have the first picture. */
export type ProductDetails = Product & {
    media: ProductMedia[];
}

export type ProductMedia = {
    id: number;
    kind: 'Picture' | 'Video' | 'YouTube';
    // The picture, or a still of the video
    pictureUrl: string;
    thumbnailUrl: string;
    largeUrl: string;
    videoUrl?: string | null;
    seconds?: number | null;
    caption: string;
    // Empty when it is for all colours
    colour: string;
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

/** Whether the sizes and colours have different prices at the moment. */
export function hasPriceRange(product: Product) {
    return product.variants.some(x => currentPrice(product, x) !== currentPrice(product));
}
