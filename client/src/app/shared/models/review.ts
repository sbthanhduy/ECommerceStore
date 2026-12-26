export type Review = {
    id: number;
    authorName: string;
    rating: number;
    comment: string;
    createdAt: string;
    isMine: boolean;
}

export type ProductReviews = {
    averageRating: number;
    count: number;
    canReview: boolean;
    reviews: Review[];
}
