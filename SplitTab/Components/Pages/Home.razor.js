export function scrollCarousel(trackElement, direction) {
    if (!trackElement) return;

    const scrollStep = Math.max(trackElement.clientWidth * 0.6, 260);
    trackElement.scrollBy({
        left: scrollStep * direction,
        behavior: "smooth"
    });
}

export function getScrollBounds(trackElement) {
    if (!trackElement) {
        return { canScrollLeft: false, canScrollRight: false };
    }

    const tolerance = 4;
    const canScrollLeft = trackElement.scrollLeft > tolerance;
    const canScrollRight =
        trackElement.scrollLeft + trackElement.clientWidth < trackElement.scrollWidth - tolerance;

    return { canScrollLeft, canScrollRight };
}