import { useEffect, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { api } from '../api/apiClient';
import Icon, { serviceIconName } from '../components/Icon';
import Layout from '../components/Layout';
import { useAuth } from '../context/AuthContext';

export default function HomePage() {
  const { user } = useAuth();
  const navigate = useNavigate();
  const [categories, setCategories] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(false);
  const [selectedCategory, setSelectedCategory] = useState('');
  const [locationInput, setLocationInput] = useState('');

  useEffect(() => {
    api
      .get('/api/categories')
      .then((data) => setCategories(Array.isArray(data) ? data : []))
      .catch(() => setError(true))
      .finally(() => setLoading(false));
  }, []);

  const handleQuickStart = (e) => {
    e.preventDefault();
    const params = new URLSearchParams();
    if (selectedCategory) params.set('category', selectedCategory);
    if (locationInput.trim()) params.set('location', locationInput.trim());
    navigate(`/explore${params.toString() ? `?${params.toString()}` : ''}`);
  };

  return (
    <Layout>
      <section className="home-hero" aria-labelledby="home-title">
        <div className="container">
          <div className="hero-layout">
            <div className="hero-copy">
              <h1 id="home-title">
                Less worrying.<br />More <span>getting it fixed.</span>
              </h1>
              <p className="hero-description">
                From a leaking tap to a light that won't turn on, find the right person for your home's everyday repairs.
              </p>
              <div className="hero-actions">
                <Link className="btn btn-primary btn-lg" to="/explore">Request a repair</Link>
                <a className="btn btn-outline-primary btn-lg" href="#services">Browse services</a>
              </div>
              <div className="hero-reassurance">
                <Icon name="shield" /> <span>Skilled technicians. Clear requests. One simple place.</span>
              </div>
            </div>

            <div className="hero-booking">
              <div className="quick-request panel">
                <h2>What needs fixing?</h2>
                <p>Start with a service and location.</p>
                <form onSubmit={handleQuickStart}>
                  <div className="quick-fields">
                    <div>
                      <label htmlFor="quick-category" className="form-label">Service</label>
                      <select
                        className="form-select"
                        id="quick-category"
                        value={selectedCategory}
                        onChange={(e) => setSelectedCategory(e.target.value)}
                        disabled={categories.length === 0}
                      >
                        <option value="">
                          {categories.length > 0
                            ? 'Choose a service'
                            : error
                            ? 'Services unavailable'
                            : loading
                            ? 'Loading services...'
                            : 'No services available'}
                        </option>
                        {categories.map((service) => (
                          <option key={service.id} value={service.id}>
                            {service.name}
                          </option>
                        ))}
                      </select>
                    </div>
                    <div>
                      <label htmlFor="quick-location" className="form-label">Location</label>
                      <div className="input-icon">
                        <Icon name="pin" />
                        <input
                          className="form-control"
                          id="quick-location"
                          value={locationInput}
                          onChange={(e) => setLocationInput(e.target.value)}
                          placeholder="location"
                          maxLength={150}
                        />
                      </div>
                    </div>
                  </div>
                  <button className="btn btn-primary w-100 quick-submit" type="submit">
                    Get started
                  </button>
                  <p className="form-footnote">Compare technicians who apply and choose one for your repair.</p>
                </form>
              </div>
              <div className="hero-card-note">
                <Icon name="check" /> One account for all your home repairs
              </div>
            </div>
          </div>
        </div>
      </section>

      <section className="service-section section-space" id="services" aria-labelledby="services-title">
        <div className="container">
          <div className="section-heading">
            <div>
              <span className="eyebrow">WHAT CAN WE HELP WITH?</span>
              <h2 id="services-title">Small fixes. A big difference.</h2>
              <p>Choose a service to get started.</p>
            </div>
          </div>

          {!loading && categories.length === 0 && (
            <p className="info-strip">
              {error
                ? 'Services are temporarily unavailable. Please try again later.'
                : 'Service categories will appear here when they are available.'}
            </p>
          )}

          <div className="service-grid">
            {categories.map((service) => (
              <Link key={service.id} className="service-tile" to={`/explore?category=${service.id}`}>
                <span className="service-tile-icon">
                  <Icon name={serviceIconName(service.name)} />
                </span>
                <span className="service-tile-name">{service.name}</span>
              </Link>
            ))}
          </div>
        </div>
      </section>

      <section className="how-section section-space" id="how-it-works">
        <div className="container">
          <div className="row gy-4 gx-lg-5">
            <div className="col-lg-4">
              <span className="eyebrow">FROM PROBLEM TO SORTED</span>
              <h2>A repair shouldn't<br />be a project.</h2>
              <p>We keep the process simple, so you can get back to your day.</p>
            </div>
            <div className="col-lg-8">
              <div className="row g-4 steps">
                <div className="col-md-4">
                  <span className="step-icon"><Icon name="file" /></span>
                  <h3>Tell us what's wrong</h3>
                  <p>Share a few details, your location, and a day that suits you.</p>
                </div>
                <div className="col-md-4">
                  <span className="step-icon"><Icon name="users" /></span>
                  <h3>Find the right help</h3>
                  <p>See who applied, compare their experience and choose your technician.</p>
                </div>
                <div className="col-md-4">
                  <span className="step-icon"><Icon name="check" /></span>
                  <h3>Get back to normal</h3>
                  <p>Track the repair in your workspace until the job is complete.</p>
                </div>
              </div>
            </div>
          </div>
        </div>
      </section>

      <section className="container technician-callout">
        <div>
          <span className="eyebrow">GOOD WITH YOUR HANDS?</span>
          <h2>Your skills belong here.</h2>
          <p>Build your technician profile and help more people in your community.</p>
        </div>
        <Link
          className="btn btn-outline-primary"
          to={user ? '/dashboard?panel=technician' : '/account?mode=register&returnUrl=/dashboard?panel=technician'}
        >
          Become a technician
        </Link>
      </section>
    </Layout>
  );
}

