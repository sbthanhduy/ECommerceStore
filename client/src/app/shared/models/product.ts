export type Product = {
    id: number;
    name: string;
    description: string;
    price: number;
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
    quantityInStock: number;
    name: string;
}